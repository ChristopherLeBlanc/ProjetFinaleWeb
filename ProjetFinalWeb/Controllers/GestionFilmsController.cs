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

        public GestionFilmsController(FilmsDbContext db, NotificationCourrielService notifications)
        {
            _db = db;
            _notifications = notifications;
        }

        [HttpGet]
        public async Task<IActionResult> Create()
        {
            if (User.IsInRole("Administrateur"))
                return Forbid();

            var modele = new FilmFormViewModel();
            await ChargerListesAsync(modele);
            return View(modele);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(FilmFormViewModel modele)
        {
            if (User.IsInRole("Administrateur"))
                return Forbid();

            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out int utilisateurId))
                return Challenge();

            modele.Titre = (modele.Titre ?? "").Trim();
            if (string.IsNullOrWhiteSpace(modele.Titre))
                ModelState.AddModelError(nameof(modele.Titre), "Le titre est obligatoire.");

            if (!ModelState.IsValid)
            {
                await ChargerListesAsync(modele);
                return View(modele);
            }

            await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                string titreCompare = modele.Titre.ToUpper();
                bool dejaPresent = await _db.Films
                    .AnyAsync(f => f.Titre.ToUpper() == titreCompare);

                if (dejaPresent)
                {
                    ModelState.AddModelError(nameof(modele.Titre),
                        "Un DVD avec ce titre existe déjà.");
                    await ChargerListesAsync(modele);
                    return View(modele);
                }

                // NoFilm = AAMMNN (ex. : 261101 = novembre 2026, no 01)
                var maintenant = DateTime.Now;
                int debutMois = ((maintenant.Year % 100) * 100 + maintenant.Month) * 100;
                int finMois = debutMois + 99;

                int dernierNoFilm = await _db.Films
                    .Where(f => f.NoFilm > debutMois && f.NoFilm <= finMois)
                    .MaxAsync(f => (int?)f.NoFilm) ?? debutMois;

                int nouveauNoFilm = dernierNoFilm + 1;
                if (nouveauNoFilm > finMois)
                {
                    ModelState.AddModelError("", "Limite de 99 DVDs ajoutés pour ce mois atteinte.");
                    await ChargerListesAsync(modele);
                    return View(modele);
                }

                int nouveauNoExemplaire = nouveauNoFilm * FacteurExemplaire + 1;

                var film = new Film { NoFilm = nouveauNoFilm };
                CopierChamps(film, modele);
                film.DateMAJ = DateTime.Now;
                film.NoUtilisateurMAJ = utilisateurId;

                var exemplaire = new Exemplaire
                {
                    NoExemplaire = nouveauNoExemplaire,
                    NoUtilisateurProprietaire = utilisateurId
                };

                _db.Films.Add(film);
                _db.Exemplaires.Add(exemplaire);
                await _db.SaveChangesAsync();
                await transaction.CommitAsync();

                string nomAjout = await _db.Utilisateurs
                    .Where(u => u.Id == utilisateurId)
                    .Select(u => u.UserName)
                    .FirstOrDefaultAsync() ?? "";

                var notification = await _notifications.NotifierParPreferenceAsync(
                    operation: "Ajout",
                    noPreference: PersonnalisationController.PrefCourrielAjout,
                    sujet: $"Nouveau DVD : {film.Titre}",
                    corps: $"Le DVD « {film.Titre} » (no {nouveauNoExemplaire}) a été ajouté à la collection " +
                           $"par {nomAjout} le {DateTime.Now:yyyy-MM-dd à HH:mm}.");

                TempData["Notification"] = JsonSerializer.Serialize(notification);
                TempData["Succes"] = "Le DVD a été ajouté.";
                return RedirectToAction("Notification", "OperationsFilms");
            }
            catch (DbUpdateException)
            {
                await transaction.RollbackAsync();
                ModelState.AddModelError("", "Enregistrement impossible. Vérifiez les valeurs sélectionnées.");
                await ChargerListesAsync(modele);
                return View(modele);
            }
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out int utilisateurId))
                return Challenge();

            var exemplaire = await _db.Exemplaires.AsNoTracking()
                .FirstOrDefaultAsync(e => e.NoExemplaire == id);
            if (exemplaire == null) return NotFound();

            bool peutModifier = User.IsInRole("Administrateur")
                             || User.IsInRole("SuperUtilisateur")
                             || await DetenteurActuelAsync(exemplaire) == utilisateurId;
            if (!peutModifier)
                return Forbid();

            // Identique à la règle existante dans FilmsController.Details().
            int noFilm = exemplaire.NoExemplaire / FacteurExemplaire;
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
                VersionEtendue = film.VersionEtendue
            };
            await ChargerListesAsync(modele);
            return View(modele);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, FilmFormViewModel modele)
        {
            if (id != modele.NoExemplaire) return BadRequest();
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out int utilisateurId))
                return Challenge();

            var exemplaire = await _db.Exemplaires.AsNoTracking()
                .FirstOrDefaultAsync(e => e.NoExemplaire == id);
            if (exemplaire == null) return NotFound();

            bool peutModifier = User.IsInRole("Administrateur")
                             || User.IsInRole("SuperUtilisateur")
                             || await DetenteurActuelAsync(exemplaire) == utilisateurId;
            if (!peutModifier)
                return Forbid();

            int noFilm = exemplaire.NoExemplaire / FacteurExemplaire;
            var film = await _db.Films.FirstOrDefaultAsync(f => f.NoFilm == noFilm);
            if (film == null) return NotFound();

            modele.Titre = (modele.Titre ?? "").Trim();
            if (string.IsNullOrWhiteSpace(modele.Titre))
                ModelState.AddModelError(nameof(modele.Titre), "Le titre est obligatoire.");

            if (ModelState.IsValid)
            {
                string titreCompare = modele.Titre.ToUpper();
                bool doublon = await _db.Films.AnyAsync(f =>
                    f.NoFilm != noFilm && f.Titre.ToUpper() == titreCompare);
                if (doublon)
                    ModelState.AddModelError(nameof(modele.Titre), "Ce titre est déjà utilisé.");
            }

            if (!ModelState.IsValid)
            {
                await ChargerListesAsync(modele);
                return View(modele);
            }

            CopierChamps(film, modele);
            film.DateMAJ = DateTime.UtcNow;
            film.NoUtilisateurMAJ = utilisateurId;
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                ModelState.AddModelError("", "Modification impossible. Vérifiez les colonnes de la base de données.");
                await ChargerListesAsync(modele);
                return View(modele);
            }

            TempData["Succes"] = "Le DVD a été modifié.";
            return RedirectToAction("Details", "Films", new { id });
        }

        private async Task<int> DetenteurActuelAsync(Exemplaire exemplaire)
        {
            int? dernierEmprunteur = await _db.EmpruntsFilms.AsNoTracking()
                .Where(e => e.NoExemplaire == exemplaire.NoExemplaire)
                .OrderByDescending(e => e.DateEmprunt)
                .Select(e => (int?)e.NoUtilisateur)
                .FirstOrDefaultAsync();

            return dernierEmprunteur ?? exemplaire.NoUtilisateurProprietaire;
        }

        private static void CopierChamps(Film film, FilmFormViewModel modele)
        {
            film.Titre = modele.Titre;
            film.TitreOriginal = modele.TitreOriginal?.Trim();
            film.AnneeSortie = modele.AnneeSortie;
            film.Categorie = modele.Categorie;
            film.Format = modele.Format;
            film.NoProducteur = modele.NoProducteur;
            film.NoRealisateur = modele.NoRealisateur;
            film.DureeMinutes = modele.DureeMinutes;
            film.NbDisques = modele.NbDisques;
            film.Resume = modele.Resume?.Trim();
            film.ImagePochette = modele.ImagePochette?.Trim();
            film.FilmOriginal = modele.FilmOriginal;
            film.VersionEtendue = modele.VersionEtendue;
        }

        private async Task ChargerListesAsync(FilmFormViewModel modele)
        {
            modele.Categories = (await _db.Categories.AsNoTracking()
                .OrderBy(x => x.Description).ToListAsync())
                .Select(x => new SelectListItem(x.Description, x.NoCategorie.ToString()))
                .ToList();

            modele.Formats = (await _db.Formats.AsNoTracking()
                .OrderBy(x => x.Description).ToListAsync())
                .Select(x => new SelectListItem(x.Description, x.NoFormat.ToString()))
                .ToList();

            modele.Producteurs = (await _db.Producteurs.AsNoTracking()
                .OrderBy(x => x.Nom).ToListAsync())
                .Select(x => new SelectListItem(x.Nom, x.NoProducteur.ToString()))
                .ToList();

            modele.Realisateurs = (await _db.Realisateurs.AsNoTracking()
                .OrderBy(x => x.Nom).ToListAsync())
                .Select(x => new SelectListItem(x.Nom, x.NoRealisateur.ToString()))
                .ToList();
        }
    }
}
