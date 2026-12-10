using System.Data;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using ProjetFinalWeb.Models;
using ProjetFinalWeb.Services;
using ProjetFinalWeb.ViewModels;

namespace ProjetFinalWeb.Controllers
{
    [Authorize]
    public class GestionFilmsController : Controller
    {
        private const int FacteurExemplaire = 100;
        private readonly FilmsDbContext _db;
private readonly NotificationCourrielService _notifications;
private readonly ILogger<GestionFilmsController> _journal;

public GestionFilmsController(
    FilmsDbContext db,
    NotificationCourrielService notifications,
    ILogger<GestionFilmsController> journal)
{
    _db = db;
    _notifications = notifications;
    _journal = journal;
}
        }

        private bool EstAdmin => User.IsInRole("Administrateur");
        private bool EstSuper => User.IsInRole("SuperUtilisateur");

        private bool TryGetUtilisateurId(out int id)
            => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out id);

        [HttpGet]
        public async Task<IActionResult> Create()
        {
            if (EstAdmin) return Forbid(); 

            var modele = new FilmFormViewModel();
            await ChargerListesAsync(modele);
            return View(modele);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(FilmFormViewModel modele)
        {
            if (EstAdmin) return Forbid();
            if (!TryGetUtilisateurId(out int acteurId)) return Challenge();

            NettoyerChamps(modele);
            if (string.IsNullOrWhiteSpace(modele.Titre))
                ModelState.AddModelError(nameof(modele.Titre), "Le titre est obligatoire.");
            await ValiderUtilisateurCibleAsync(modele, acteurId, pourModification: false);
            await ValiderReferencesAsync(modele);

            if (!ModelState.IsValid)
            {
                await ChargerListesAsync(modele);
                return View(modele);
            }

            await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                string titreCompare = modele.Titre.ToUpper();
                if (await _db.Films.AnyAsync(f => f.Titre.ToUpper() == titreCompare))
                {
                    ModelState.AddModelError(nameof(modele.Titre), "Un film avec ce titre existe déjà.");
                    await ChargerListesAsync(modele);
                    return View(modele);
                }

                DateTime maintenant = DateTime.Now;
                int debutMois = ((maintenant.Year % 100) * 100 + maintenant.Month) * 100;
                int finMois = debutMois + 99;
                int dernier = await _db.Films
                    .Where(f => f.NoFilm > debutMois && f.NoFilm <= finMois)
                    .MaxAsync(f => (int?)f.NoFilm) ?? debutMois;

                int noFilm = dernier + 1;
                if (noFilm > finMois)
                {
                    ModelState.AddModelError("", "La limite de 99 nouveaux films pour ce mois est atteinte.");
                    await ChargerListesAsync(modele);
                    return View(modele);
                }

                int noExemplaire = noFilm * FacteurExemplaire + 1;
                var film = new Film { NoFilm = noFilm };
                CopierChamps(film, modele);
                film.DateMAJ = maintenant;
                film.NoUtilisateurMAJ = acteurId; 

                var exemplaire = new Exemplaire
                {
                    NoExemplaire = noExemplaire,
                    NoUtilisateurProprietaire = modele.NoUtilisateurCible!.Value
                };

                _db.Films.Add(film);
                _db.Exemplaires.Add(exemplaire);
                AjouterRelations(noFilm, modele);
                await _db.SaveChangesAsync();
                await transaction.CommitAsync();

string nomAjout = await _db.Utilisateurs
    .Where(u => u.Id == acteurId)
    .Select(u => u.UserName)
    .FirstOrDefaultAsync() ?? "";

var notification = await _notifications.NotifierParPreferenceAsync(
    operation: "Ajout",
    noPreference: PersonnalisationController.PrefCourrielAjout,
    sujet: $"Nouveau DVD : {film.Titre}",
    corps: $"Le DVD « {film.Titre} » (no {noExemplaire}) a été ajouté à la collection " +
           $"par {nomAjout} le {DateTime.Now:yyyy-MM-dd à HH:mm}.");

TempData["Notification"] = JsonSerializer.Serialize(notification);
TempData["Succes"] = "Le DVD a été ajouté.";
return RedirectToAction("Notification", "OperationsFilms");
            }
            catch (DbUpdateException exception)
            {
                await transaction.RollbackAsync();
                _journal.LogError(exception, "Erreur SQL lors de l'ajout d'un DVD.");
                ModelState.AddModelError("", "Impossible d'enregistrer le DVD. Vérifiez les références et les colonnes SQL (voir journal de Visual Studio).");
                await ChargerListesAsync(modele);
                return View(modele);
            }
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            if (!TryGetUtilisateurId(out int acteurId)) return Challenge();

            var exemplaire = await _db.Exemplaires.AsNoTracking()
                .FirstOrDefaultAsync(e => e.NoExemplaire == id);
            if (exemplaire == null) return NotFound();

            int detenteur = await DetenteurActuelAsync(exemplaire);
            if (!(EstAdmin || EstSuper || detenteur == acteurId)) return Forbid();

            int noFilm = id / FacteurExemplaire;
            var film = await _db.Films.AsNoTracking()
                .FirstOrDefaultAsync(f => f.NoFilm == noFilm);
            if (film == null) return NotFound();

            var modele = new FilmFormViewModel
            {
                NoExemplaire = id,
                Titre = film.Titre,
                TitreOriginal = film.TitreOriginal,
                AnneeSortie = film.AnneeSortie,
                Categorie = film.Categorie,
                Format = film.Format,
                NoProducteur = film.NoProducteur,
                NoRealisateur = film.NoRealisateur,
                DureeMinutes = film.DureeMinutes,
                NbDisques = film.NbDisques,
                Resume = film.Resume,
                ImagePochette = film.ImagePochette,
                FilmOriginal = film.FilmOriginal,
                VersionEtendue = film.VersionEtendue,
                Xtra = film.Xtra,
                NomDetenteurActuel = await NomUtilisateurAsync(detenteur),
                NoUtilisateurCible = EstSuper ? null : detenteur,
                ActeurIds = await _db.FilmsActeurs.AsNoTracking()
                    .Where(x => x.NoFilm == noFilm).Select(x => x.NoActeur).ToListAsync(),
                LangueIds = await _db.FilmsLangues.AsNoTracking()
                    .Where(x => x.NoFilm == noFilm).Select(x => x.NoLangue).ToListAsync(),
                SousTitreIds = await _db.FilmsSousTitres.AsNoTracking()
                    .Where(x => x.NoFilm == noFilm).Select(x => x.NoSousTitre).ToListAsync(),
                SupplementIds = await _db.FilmsSupplements.AsNoTracking()
                    .Where(x => x.NoFilm == noFilm).Select(x => x.NoSupplement).ToListAsync()
            };

            await ChargerListesAsync(modele);
            return View(modele);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, FilmFormViewModel modele)
        {
            if (id != modele.NoExemplaire) return BadRequest();
            if (!TryGetUtilisateurId(out int acteurId)) return Challenge();

            var exemplaire = await _db.Exemplaires.AsNoTracking()
                .FirstOrDefaultAsync(e => e.NoExemplaire == id);
            if (exemplaire == null) return NotFound();

            int detenteur = await DetenteurActuelAsync(exemplaire);
            if (!(EstAdmin || EstSuper || detenteur == acteurId)) return Forbid();

            int noFilm = id / FacteurExemplaire;
            var film = await _db.Films.FirstOrDefaultAsync(f => f.NoFilm == noFilm);
            if (film == null) return NotFound();

            modele.NomDetenteurActuel = await NomUtilisateurAsync(detenteur);
            NettoyerChamps(modele);
            if (string.IsNullOrWhiteSpace(modele.Titre))
                ModelState.AddModelError(nameof(modele.Titre), "Le titre est obligatoire.");
            await ValiderUtilisateurCibleAsync(modele, acteurId, pourModification: true, detenteur: detenteur);
            await ValiderReferencesAsync(modele);

            if (ModelState.IsValid)
            {
                string titreCompare = modele.Titre.ToUpper();
                if (await _db.Films.AnyAsync(f => f.NoFilm != noFilm && f.Titre.ToUpper() == titreCompare))
                    ModelState.AddModelError(nameof(modele.Titre), "Ce titre est déjà utilisé.");
            }

            if (!ModelState.IsValid)
            {
                await ChargerListesAsync(modele);
                return View(modele);
            }

            await using var transaction = await _db.Database.BeginTransactionAsync();
            try
            {
                CopierChamps(film, modele);
                film.DateMAJ = DateTime.Now;
                film.NoUtilisateurMAJ = acteurId;
                await SynchroniserRelationsAsync(noFilm, modele);
                await _db.SaveChangesAsync();
                await transaction.CommitAsync();

                TempData["Succes"] = "Le DVD a été modifié avec succès.";
                return RedirectToAction("Details", "Films", new { id });
            }
            catch (DbUpdateException exception)
            {
                await transaction.RollbackAsync();
                _journal.LogError(exception, "Erreur SQL lors de la modification du DVD {NoExemplaire}.", id);
                ModelState.AddModelError("", "Impossible de modifier le DVD. Vérifiez les colonnes SQL (voir journal de Visual Studio).");
                await ChargerListesAsync(modele);
                return View(modele);
            }
        }

        private async Task ValiderUtilisateurCibleAsync(FilmFormViewModel modele, int acteurId,
            bool pourModification, int? detenteur = null)
        {
            if (!EstSuper)
            {
          
                modele.NoUtilisateurCible = pourModification ? detenteur : acteurId;
                return;
            }

            if (modele.NoUtilisateurCible is not int cible)
            {
                ModelState.AddModelError(nameof(modele.NoUtilisateurCible),
                    "Le superutilisateur doit choisir la personne pour qui il effectue l'opération.");
                return;
            }

            bool existe = await _db.Utilisateurs.AsNoTracking()
                .AnyAsync(u => u.Id == cible && u.TypeUtilisateur != "A");
            if (!existe)
                ModelState.AddModelError(nameof(modele.NoUtilisateurCible), "Utilisateur sélectionné invalide.");
            else if (pourModification && cible != detenteur)
                ModelState.AddModelError(nameof(modele.NoUtilisateurCible),
                    "Choisissez le détenteur actuel de ce DVD pour confirmer pour qui vous intervenez.");
        }

        private async Task ValiderReferencesAsync(FilmFormViewModel modele)
        {
            if (modele.Categorie is int cat && !await _db.Categories.AnyAsync(x => x.NoCategorie == cat))
                ModelState.AddModelError(nameof(modele.Categorie), "Catégorie inexistante.");
            if (modele.Format is int fmt && !await _db.Formats.AnyAsync(x => x.NoFormat == fmt))
                ModelState.AddModelError(nameof(modele.Format), "Format inexistant.");
            if (modele.NoProducteur is int prod && !await _db.Producteurs.AnyAsync(x => x.NoProducteur == prod))
                ModelState.AddModelError(nameof(modele.NoProducteur), "Producteur inexistant.");
            if (modele.NoRealisateur is int real && !await _db.Realisateurs.AnyAsync(x => x.NoRealisateur == real))
                ModelState.AddModelError(nameof(modele.NoRealisateur), "Réalisateur inexistant.");

            if (modele.ActeurIds.Except(await _db.Acteurs.Select(x => x.NoActeur).ToListAsync()).Any())
                ModelState.AddModelError(nameof(modele.ActeurIds), "Acteur sélectionné invalide.");
            if (modele.LangueIds.Except(await _db.Langues.Select(x => x.NoLangue).ToListAsync()).Any())
                ModelState.AddModelError(nameof(modele.LangueIds), "Langue sélectionnée invalide.");
            if (modele.SousTitreIds.Except(await _db.SousTitres.Select(x => x.NoSousTitre).ToListAsync()).Any())
                ModelState.AddModelError(nameof(modele.SousTitreIds), "Sous-titre sélectionné invalide.");
            if (modele.SupplementIds.Except(await _db.Supplements.Select(x => x.NoSupplement).ToListAsync()).Any())
                ModelState.AddModelError(nameof(modele.SupplementIds), "Supplément sélectionné invalide.");
        }

        private async Task<int> DetenteurActuelAsync(Exemplaire exemplaire)
        {
            int? dernier = await _db.EmpruntsFilms.AsNoTracking()
                .Where(x => x.NoExemplaire == exemplaire.NoExemplaire)
                .OrderByDescending(x => x.DateEmprunt)
                .Select(x => (int?)x.NoUtilisateur)
                .FirstOrDefaultAsync();
            return dernier ?? exemplaire.NoUtilisateurProprietaire;
        }

        private async Task<string> NomUtilisateurAsync(int id)
            => await _db.Utilisateurs.AsNoTracking().Where(u => u.Id == id)
                .Select(u => u.UserName).FirstOrDefaultAsync() ?? "(inconnu)";

        private static void NettoyerChamps(FilmFormViewModel modele)
        {
            modele.Titre = (modele.Titre ?? "").Trim();
            modele.TitreOriginal = modele.TitreOriginal?.Trim();
            modele.Resume = modele.Resume?.Trim();
            modele.ImagePochette = modele.ImagePochette?.Trim();
            modele.Xtra = modele.Xtra?.Trim();
            modele.ActeurIds ??= new();
            modele.LangueIds ??= new();
            modele.SousTitreIds ??= new();
            modele.SupplementIds ??= new();
        }

        private static void CopierChamps(Film film, FilmFormViewModel modele)
        {
            film.Titre = modele.Titre;
            film.TitreOriginal = modele.TitreOriginal;
            film.AnneeSortie = modele.AnneeSortie;
            film.Categorie = modele.Categorie;
            film.Format = modele.Format;
            film.NoProducteur = modele.NoProducteur;
            film.NoRealisateur = modele.NoRealisateur;
            film.DureeMinutes = modele.DureeMinutes;
            film.NbDisques = modele.NbDisques;
            film.Resume = modele.Resume;
            film.ImagePochette = modele.ImagePochette;
            film.FilmOriginal = modele.FilmOriginal;
            film.VersionEtendue = modele.VersionEtendue;
            film.Xtra = modele.Xtra;
        }

        private void AjouterRelations(int noFilm, FilmFormViewModel modele)
        {
            _db.FilmsActeurs.AddRange(modele.ActeurIds.Distinct()
                .Select(id => new FilmActeur { NoFilm = noFilm, NoActeur = id }));
            _db.FilmsLangues.AddRange(modele.LangueIds.Distinct()
                .Select(id => new FilmLangue { NoFilm = noFilm, NoLangue = id }));
            _db.FilmsSousTitres.AddRange(modele.SousTitreIds.Distinct()
                .Select(id => new FilmSousTitre { NoFilm = noFilm, NoSousTitre = id }));
            _db.FilmsSupplements.AddRange(modele.SupplementIds.Distinct()
                .Select(id => new FilmSupplement { NoFilm = noFilm, NoSupplement = id }));
        }

        private async Task SynchroniserRelationsAsync(int noFilm, FilmFormViewModel modele)
        {
            var acteurs = await _db.FilmsActeurs.Where(x => x.NoFilm == noFilm).ToListAsync();
            var actuelsA = acteurs.Select(x => x.NoActeur).ToHashSet();
            var voulusA = modele.ActeurIds.ToHashSet();
            _db.FilmsActeurs.RemoveRange(acteurs.Where(x => !voulusA.Contains(x.NoActeur)));
            _db.FilmsActeurs.AddRange(voulusA.Except(actuelsA).Select(id => new FilmActeur { NoFilm = noFilm, NoActeur = id }));

            var langues = await _db.FilmsLangues.Where(x => x.NoFilm == noFilm).ToListAsync();
            var actuelsL = langues.Select(x => x.NoLangue).ToHashSet();
            var voulusL = modele.LangueIds.ToHashSet();
            _db.FilmsLangues.RemoveRange(langues.Where(x => !voulusL.Contains(x.NoLangue)));
            _db.FilmsLangues.AddRange(voulusL.Except(actuelsL).Select(id => new FilmLangue { NoFilm = noFilm, NoLangue = id }));

            var sousTitres = await _db.FilmsSousTitres.Where(x => x.NoFilm == noFilm).ToListAsync();
            var actuelsS = sousTitres.Select(x => x.NoSousTitre).ToHashSet();
            var voulusS = modele.SousTitreIds.ToHashSet();
            _db.FilmsSousTitres.RemoveRange(sousTitres.Where(x => !voulusS.Contains(x.NoSousTitre)));
            _db.FilmsSousTitres.AddRange(voulusS.Except(actuelsS).Select(id => new FilmSousTitre { NoFilm = noFilm, NoSousTitre = id }));

            var supplements = await _db.FilmsSupplements.Where(x => x.NoFilm == noFilm).ToListAsync();
            var actuelsP = supplements.Select(x => x.NoSupplement).ToHashSet();
            var voulusP = modele.SupplementIds.ToHashSet();
            _db.FilmsSupplements.RemoveRange(supplements.Where(x => !voulusP.Contains(x.NoSupplement)));
            _db.FilmsSupplements.AddRange(voulusP.Except(actuelsP).Select(id => new FilmSupplement { NoFilm = noFilm, NoSupplement = id }));
        }

        private async Task ChargerListesAsync(FilmFormViewModel modele)
        {
            modele.Categories = (await _db.Categories.AsNoTracking().OrderBy(x => x.Description).ToListAsync())
                .Select(x => new SelectListItem(x.Description, x.NoCategorie.ToString())).ToList();
            modele.Formats = (await _db.Formats.AsNoTracking().OrderBy(x => x.Description).ToListAsync())
                .Select(x => new SelectListItem(x.Description, x.NoFormat.ToString())).ToList();
            modele.Producteurs = (await _db.Producteurs.AsNoTracking().OrderBy(x => x.Nom).ToListAsync())
                .Select(x => new SelectListItem(x.Nom, x.NoProducteur.ToString())).ToList();
            modele.Realisateurs = (await _db.Realisateurs.AsNoTracking().OrderBy(x => x.Nom).ToListAsync())
                .Select(x => new SelectListItem(x.Nom, x.NoRealisateur.ToString())).ToList();
            modele.Acteurs = (await _db.Acteurs.AsNoTracking().OrderBy(x => x.Nom).ToListAsync())
                .Select(x => new SelectListItem(x.Nom, x.NoActeur.ToString())).ToList();
            modele.Langues = (await _db.Langues.AsNoTracking().OrderBy(x => x.Nom).ToListAsync())
                .Select(x => new SelectListItem(x.Nom, x.NoLangue.ToString())).ToList();
            modele.SousTitres = (await _db.SousTitres.AsNoTracking().OrderBy(x => x.LangueSousTitre).ToListAsync())
                .Select(x => new SelectListItem(x.LangueSousTitre, x.NoSousTitre.ToString())).ToList();
            modele.Supplements = (await _db.Supplements.AsNoTracking().OrderBy(x => x.Description).ToListAsync())
                .Select(x => new SelectListItem(x.Description, x.NoSupplement.ToString())).ToList();

            if (EstSuper)
                modele.UtilisateursCibles = (await _db.Utilisateurs.AsNoTracking()
                    .Where(u => u.TypeUtilisateur != "A")
                    .OrderBy(u => u.UserName).ToListAsync())
                    .Select(u => new SelectListItem(u.UserName ?? "(sans nom)", u.Id.ToString())).ToList();
        }
    }
}
