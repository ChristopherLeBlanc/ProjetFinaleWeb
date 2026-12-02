using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using ProjetFinalWeb.Models;
using ProjetFinalWeb.ViewModels;

namespace ProjetFinalWeb.Controllers
{
  
    [Authorize]
    public class OperationsFilmsController : Controller
    {
        private const int FacteurExemplaire = 100;          
        private const int PrefCourrielAppropriation = 4;    
        private const int PrefCourrielSuppression = 5;    

        private readonly FilmsDbContext _db;

        public OperationsFilmsController(FilmsDbContext db)
        {
            _db = db;
        }

        private bool EstAdmin => User.IsInRole("Administrateur");
        private bool EstSuper => User.IsInRole("SuperUtilisateur");

        // SUPPRESSION

        [HttpGet]
        public async Task<IActionResult> Delete(int id)
        {
            if (!TryGetUtilisateurId(out int utilisateurId))
                return Challenge();

            var exemplaire = await _db.Exemplaires.AsNoTracking()
                .FirstOrDefaultAsync(e => e.NoExemplaire == id);
            if (exemplaire == null)
                return NotFound();

            int detenteur = await DetenteurActuelAsync(id, exemplaire.NoUtilisateurProprietaire);
            if (!PeutSupprimer(detenteur, utilisateurId))
                return Forbid();

            var modele = await ConstruireModeleAsync(exemplaire, detenteur);
            if (modele == null)
                return NotFound();

            return View(modele);
        }

        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            if (!TryGetUtilisateurId(out int utilisateurId))
                return Challenge();

            var exemplaire = await _db.Exemplaires
                .FirstOrDefaultAsync(e => e.NoExemplaire == id);
            if (exemplaire == null)
            {
                TempData["Erreur"] = "Ce DVD n'existe plus (il a peut-être déjà été supprimé).";
                return RedirectToAction("Index", "Films");
            }

            int detenteur = await DetenteurActuelAsync(id, exemplaire.NoUtilisateurProprietaire);
            if (!PeutSupprimer(detenteur, utilisateurId))
                return Forbid();

            int noFilm = id / FacteurExemplaire;
            string titre = await _db.Films
                .Where(f => f.NoFilm == noFilm)
                .Select(f => f.Titre)
                .FirstOrDefaultAsync() ?? "DVD";
            string nomDetenteur = await NomUtilisateurAsync(detenteur);
            string nomCourant = await NomUtilisateurAsync(utilisateurId);

            await using var transaction = await _db.Database.BeginTransactionAsync();
            try
            {
                // Historique 
                _db.EmpruntsFilms.RemoveRange(
                    await _db.EmpruntsFilms.Where(e => e.NoExemplaire == id).ToListAsync());

                _db.Exemplaires.Remove(exemplaire);
                await _db.SaveChangesAsync();

                int debut = noFilm * FacteurExemplaire;
                int fin = debut + FacteurExemplaire - 1;
                bool resteExemplaires = await _db.Exemplaires
                    .AnyAsync(e => e.NoExemplaire >= debut && e.NoExemplaire <= fin);

                if (!resteExemplaires)
                {
                    _db.FilmsActeurs.RemoveRange(_db.FilmsActeurs.Where(x => x.NoFilm == noFilm));
                    _db.FilmsLangues.RemoveRange(_db.FilmsLangues.Where(x => x.NoFilm == noFilm));
                    _db.FilmsSousTitres.RemoveRange(_db.FilmsSousTitres.Where(x => x.NoFilm == noFilm));
                    _db.FilmsSupplements.RemoveRange(_db.FilmsSupplements.Where(x => x.NoFilm == noFilm));

                    var film = await _db.Films.FirstOrDefaultAsync(f => f.NoFilm == noFilm);
                    if (film != null)
                        _db.Films.Remove(film);

                    await _db.SaveChangesAsync();
                }

                await transaction.CommitAsync();
            }
            catch (DbUpdateException)
            {
                await transaction.RollbackAsync();
                TempData["Erreur"] = $"Impossible de supprimer « {titre} ». Réessayez plus tard.";
                return RedirectToAction(nameof(Delete), new { id });
            }

            string pourQui = detenteur != utilisateurId
                ? $" pour le compte de {nomDetenteur}"
                : "";

            await PreparerNotificationAsync(
                operation: "Suppression",
                noPreference: PrefCourrielSuppression,
                sujet: $"DVD retiré : {titre}",
                corps: $"Le DVD « {titre} » (no {id}) a été retiré de la collection par {nomCourant}{pourQui} " +
                       $"le {DateTime.Now:yyyy-MM-dd à HH:mm}.");

            TempData["Succes"] = $"« {titre} » a été supprimé.";
            return RedirectToAction(nameof(Notification));
        }

        // Appropriation

        [HttpGet]
        public async Task<IActionResult> Appropriation(int id)
        {
            if (!TryGetUtilisateurId(out int utilisateurId))
                return Challenge();

            if (EstAdmin)   
                return Forbid();

            var exemplaire = await _db.Exemplaires.AsNoTracking()
                .FirstOrDefaultAsync(e => e.NoExemplaire == id);
            if (exemplaire == null)
                return NotFound();

            int detenteur = await DetenteurActuelAsync(id, exemplaire.NoUtilisateurProprietaire);

            if (!EstSuper && detenteur == utilisateurId)
            {
                TempData["Erreur"] = "Vous avez déjà ce DVD en main.";
                return RedirectToAction("Index", "Films");
            }

            var modele = await ConstruireModeleAsync(exemplaire, detenteur);
            if (modele == null)
                return NotFound();

            if (EstSuper)
            {
                modele.Utilisateurs = await ListeNouveauxDetenteursAsync(detenteur);
                modele.NoNouveauDetenteur = detenteur != utilisateurId ? utilisateurId : null;
            }

            return View(modele);
        }

        [HttpPost, ActionName("Appropriation")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AppropriationConfirmee(int id, int? noNouveauDetenteur)
        {
            if (!TryGetUtilisateurId(out int utilisateurId))
                return Challenge();

            if (EstAdmin)
                return Forbid();

            var exemplaire = await _db.Exemplaires.AsNoTracking()
                .FirstOrDefaultAsync(e => e.NoExemplaire == id);
            if (exemplaire == null)
            {
                TempData["Erreur"] = "Ce DVD n'existe plus.";
                return RedirectToAction("Index", "Films");
            }

            int ancienDetenteur = await DetenteurActuelAsync(id, exemplaire.NoUtilisateurProprietaire);

            int nouveauDetenteur = utilisateurId;
            if (EstSuper)
            {
                if (noNouveauDetenteur == null)
                {
                    TempData["Erreur"] = "Choisissez l'utilisateur qui aura le DVD en main.";
                    return RedirectToAction(nameof(Appropriation), new { id });
                }

                bool valide = await _db.Utilisateurs.AnyAsync(u =>
                    u.Id == noNouveauDetenteur.Value && u.TypeUtilisateur != "A");
                if (!valide)
                    return BadRequest();

                nouveauDetenteur = noNouveauDetenteur.Value;
            }

            if (nouveauDetenteur == ancienDetenteur)
            {
                TempData["Erreur"] = "Cet utilisateur a déjà ce DVD en main.";
                return RedirectToAction(nameof(Appropriation), new { id });
            }

            int noFilm = id / FacteurExemplaire;
            var film = await _db.Films.FirstOrDefaultAsync(f => f.NoFilm == noFilm);
            if (film == null)
                return NotFound();

            try
            {
                var emprunt = await _db.EmpruntsFilms.FirstOrDefaultAsync(e =>
                    e.NoExemplaire == id && e.NoUtilisateur == nouveauDetenteur);

                if (emprunt == null)
                {
                    _db.EmpruntsFilms.Add(new EmpruntFilm
                    {
                        NoExemplaire = id,
                        NoUtilisateur = nouveauDetenteur,
                        DateEmprunt = DateTime.Now
                    });
                }
                else
                {
                    emprunt.DateEmprunt = DateTime.Now;
                }

                film.DateMAJ = DateTime.Now;
                film.NoUtilisateurMAJ = utilisateurId;

                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                TempData["Erreur"] = "L'appropriation a échoué. Réessayez plus tard.";
                return RedirectToAction(nameof(Appropriation), new { id });
            }

            string nomAncien = await NomUtilisateurAsync(ancienDetenteur);
            string nomNouveau = await NomUtilisateurAsync(nouveauDetenteur);
            string nomCourant = await NomUtilisateurAsync(utilisateurId);
            string parQui = nouveauDetenteur != utilisateurId ? $" (opération faite par {nomCourant})" : "";

            await PreparerNotificationAsync(
                operation: "Appropriation",
                noPreference: PrefCourrielAppropriation,
                sujet: $"DVD changé de main : {film.Titre}",
                corps: $"Le DVD « {film.Titre} » (no {id}) est passé de {nomAncien} à {nomNouveau}{parQui} " +
                       $"le {DateTime.Now:yyyy-MM-dd à HH:mm}.");
            TempData["Succes"] = $"« {film.Titre} » est maintenant en main de {nomNouveau}.";
            return RedirectToAction(nameof(Notification));
        }

        // Courriel

        [HttpGet]
        public IActionResult Notification()
        {
            if (TempData["Notification"] is not string json)
                return RedirectToAction("Index", "Films");

            var modele = JsonSerializer.Deserialize<NotificationViewModel>(json);
            if (modele == null)
                return RedirectToAction("Index", "Films");

            return View(modele);
        }

         // ------------

        private bool TryGetUtilisateurId(out int utilisateurId)
            => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out utilisateurId);

        private bool PeutSupprimer(int detenteur, int utilisateurId)
            => EstAdmin || EstSuper || detenteur == utilisateurId;

      
        private async Task<int> DetenteurActuelAsync(int noExemplaire, int noProprietaire)
        {
            int? dernier = await _db.EmpruntsFilms.AsNoTracking()
                .Where(e => e.NoExemplaire == noExemplaire)
                .OrderByDescending(e => e.DateEmprunt)
                .Select(e => (int?)e.NoUtilisateur)
                .FirstOrDefaultAsync();

            return dernier ?? noProprietaire;
        }

        private async Task<string> NomUtilisateurAsync(int id)
            => await _db.Utilisateurs
                   .Where(u => u.Id == id)
                   .Select(u => u.UserName)
                   .FirstOrDefaultAsync() ?? "";

        // pas l'admin- détenteur actuel
        private async Task<List<SelectListItem>> ListeNouveauxDetenteursAsync(int detenteurActuel)
            => (await _db.Utilisateurs.AsNoTracking()
                    .Where(u => u.TypeUtilisateur != "A" && u.Id != detenteurActuel)
                    .OrderBy(u => u.UserName)
                    .ToListAsync())
               .Select(u => new SelectListItem(u.UserName, u.Id.ToString()))
               .ToList();

        // UtilisateursPreferences
        private async Task PreparerNotificationAsync(string operation, int noPreference, string sujet, string corps)
        {
            var destinataires = await (
                    from up in _db.UtilisateursPreferences
                    join u in _db.Utilisateurs on up.NoUtilisateur equals u.Id
                    where up.NoPreference == noPreference && u.Email != null
                    orderby u.Email
                    select u.Email!)
                .Distinct()
                .ToListAsync();

            var notification = new NotificationViewModel
            { 
                Operation = operation,
                Sujet = sujet,
                Corps = corps,
                Destinataires = destinataires
            };
            TempData["Notification"] = JsonSerializer.Serialize(notification);
        }

        // det
        private async Task<OperationFilmViewModel?> ConstruireModeleAsync(Exemplaire exemplaire, int detenteur)
        {
            int noFilm = exemplaire.NoExemplaire / FacteurExemplaire;

            var film = await _db.Films.AsNoTracking()
                .Include(f => f.CategorieInfo)
                .Include(f => f.FormatInfo)
                .Include(f => f.Producteur)
                .Include(f => f.Realisateur)
                .Include(f => f.UtilisateurMAJ)
                .FirstOrDefaultAsync(f => f.NoFilm == noFilm);
            if (film == null)
                return null;

            int debut = noFilm * FacteurExemplaire;
            int fin = debut + FacteurExemplaire - 1;

            return new OperationFilmViewModel
            {
                NoExemplaire = exemplaire.NoExemplaire,
                Film = film,
                Acteurs = await _db.FilmsActeurs
                    .Where(x => x.NoFilm == noFilm)
                    .Select(x => x.Acteur!.Nom)
                    .OrderBy(n => n).Take(3).ToListAsync(),
                Supplements = await _db.FilmsSupplements
                    .Where(x => x.NoFilm == noFilm)
                    .Select(x => x.Supplement!.Description)
                    .OrderBy(n => n).Take(3).ToListAsync(),
                Langues = await _db.FilmsLangues
                    .Where(x => x.NoFilm == noFilm)
                    .Select(x => x.Langue!.Nom)
                    .OrderBy(n => n).ToListAsync(),
                SousTitres = await _db.FilmsSousTitres
                    .Where(x => x.NoFilm == noFilm)
                    .Select(x => x.SousTitre!.LangueSousTitre)
                    .OrderBy(n => n).ToListAsync(),
                NomProprietaire = await NomUtilisateurAsync(exemplaire.NoUtilisateurProprietaire),
                NoDetenteur = detenteur,
                NomDetenteur = await NomUtilisateurAsync(detenteur),
                NbExemplairesDuFilm = await _db.Exemplaires
                    .CountAsync(e => e.NoExemplaire >= debut && e.NoExemplaire <= fin)
            };
        }
    }
}