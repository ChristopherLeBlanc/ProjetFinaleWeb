using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProjetFinalWeb.Models;
using ProjetFinalWeb.Services;
using ProjetFinalWeb.ViewModels;

namespace ProjetFinalWeb.Controllers
{
    [Authorize(Roles = "Administrateur")]
    public class AdminUtilisateursController : Controller
    {
        private readonly FilmsDbContext _db;
        private readonly UserManager<Utilisateur> _userManager;
        private readonly NotificationCourrielService _notifications;

        public AdminUtilisateursController(
            FilmsDbContext db,
            UserManager<Utilisateur> userManager,
            NotificationCourrielService notifications)
        {
            _db = db;
            _userManager = userManager;
            _notifications = notifications;
        }

        // ---------------------------------------------------------- TABLEAU

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var utilisateurs = await _db.Utilisateurs.AsNoTracking()
                .Where(u => u.TypeUtilisateur != "A")
                .OrderBy(u => u.UserName)
                .ToListAsync();

            var nbDvds = await _db.Exemplaires.AsNoTracking()
                .GroupBy(e => e.NoUtilisateurProprietaire)
                .Select(g => new { Id = g.Key, N = g.Count() })
                .ToDictionaryAsync(x => x.Id, x => x.N);

            var lignes = utilisateurs.Select((u, i) => new UtilisateurLigneViewModel
            {
                Numero = i + 1,
                Id = u.Id,
                Nom = u.UserName ?? "",
                Courriel = u.Email ?? "",
                Type = u.TypeUtilisateur,
                NbDvdsProprietaire = nbDvds.TryGetValue(u.Id, out int n) ? n : 0
            }).ToList();

            return View(lignes);
        }

        // ---------------------------------------------------------- AJOUT

        [HttpGet]
        public IActionResult Create()
        {
            return View("Formulaire", new UtilisateurFormViewModel { EstCreation = true });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(UtilisateurFormViewModel model)
        {
            model.EstCreation = true;
            model.NomUtilisateur = (model.NomUtilisateur ?? "").Trim();
            model.Courriel = (model.Courriel ?? "").Trim();

            if (string.IsNullOrWhiteSpace(model.MotDePasse))
                ModelState.AddModelError(nameof(model.MotDePasse), "Le mot de passe est obligatoire.");

            await ValiderUniciteAsync(model, null);

            if (!ModelState.IsValid)
                return View("Formulaire", model);

            var utilisateur = new Utilisateur
            {
                UserName = model.NomUtilisateur,
                Email = model.Courriel,
                TypeUtilisateur = model.TypeUtilisateur,
                EmailConfirmed = true
            };

            var resultat = await _userManager.CreateAsync(utilisateur, model.MotDePasse!);
            if (!resultat.Succeeded)
            {
                foreach (var erreur in resultat.Errors)
                    ModelState.AddModelError("", Traduire(erreur));
                return View("Formulaire", model);
            }

            // Préférences par défaut (courriels actifs, 12 DVDs par page)
            await PersonnalisationController.InitialiserParDefautAsync(_db, utilisateur.Id);

            string typeTexte = utilisateur.TypeUtilisateur == "S" ? "superutilisateur" : "utilisateur";
            var notification = await _notifications.EnvoyerNotificationAsync(
                operation: "Enregistrement d'un utilisateur",
                sujet: "Votre compte a été créé",
                corps: $"Bonjour {utilisateur.UserName}, votre compte {typeTexte} a été créé. " +
                       $"Vous pouvez maintenant vous connecter avec votre prénom ou votre courriel " +
                       $"et le mot de passe qui vous a été remis par l'administrateur.",
                destinataires: new List<string> { utilisateur.Email! });
            TempData["Notification"] = JsonSerializer.Serialize(notification);
            TempData["Succes"] = $"L'utilisateur « {utilisateur.UserName} » a été ajouté.";

            return RedirectToAction("Notification", "OperationsFilms");
        }

        // ---------------------------------------------------------- MODIFICATION

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var utilisateur = await _userManager.FindByIdAsync(id.ToString());
            if (utilisateur == null) return NotFound();
            if (utilisateur.TypeUtilisateur == "A") return Forbid();

            return View("Formulaire", new UtilisateurFormViewModel
            {
                Id = utilisateur.Id,
                EstCreation = false,
                NomUtilisateur = utilisateur.UserName ?? "",
                Courriel = utilisateur.Email ?? "",
                TypeUtilisateur = utilisateur.TypeUtilisateur
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, UtilisateurFormViewModel model)
        {
            if (id != model.Id) return BadRequest();

            var utilisateur = await _userManager.FindByIdAsync(id.ToString());
            if (utilisateur == null) return NotFound();
            if (utilisateur.TypeUtilisateur == "A") return Forbid();

            model.EstCreation = false;
            model.NomUtilisateur = (model.NomUtilisateur ?? "").Trim();
            model.Courriel = (model.Courriel ?? "").Trim();

            await ValiderUniciteAsync(model, id);

            if (!ModelState.IsValid)
                return View("Formulaire", model);

            bool typeChange = utilisateur.TypeUtilisateur != model.TypeUtilisateur;

            utilisateur.UserName = model.NomUtilisateur;
            utilisateur.Email = model.Courriel;
            utilisateur.TypeUtilisateur = model.TypeUtilisateur;

            var resultat = await _userManager.UpdateAsync(utilisateur);
            if (!resultat.Succeeded)
            {
                foreach (var erreur in resultat.Errors)
                    ModelState.AddModelError("", Traduire(erreur));
                return View("Formulaire", model);
            }

            // Nouveau mot de passe (facultatif)
            if (!string.IsNullOrWhiteSpace(model.MotDePasse))
            {
                string jeton = await _userManager.GeneratePasswordResetTokenAsync(utilisateur);
                var resMdp = await _userManager.ResetPasswordAsync(utilisateur, jeton, model.MotDePasse);
                if (!resMdp.Succeeded)
                {
                    foreach (var erreur in resMdp.Errors)
                        ModelState.AddModelError(nameof(model.MotDePasse), Traduire(erreur));
                    return View("Formulaire", model);
                }
            }

            // Force la mise à jour du rôle à la prochaine validation du cookie
            if (typeChange)
                await _userManager.UpdateSecurityStampAsync(utilisateur);

            TempData["Succes"] = $"L'utilisateur « {utilisateur.UserName} » a été modifié.";
            return RedirectToAction(nameof(Index));
        }

        // ---------------------------------------------------------- SUPPRESSION

        [HttpGet]
        public async Task<IActionResult> Delete(int id)
        {
            var utilisateur = await _userManager.FindByIdAsync(id.ToString());
            if (utilisateur == null) return NotFound();
            if (utilisateur.TypeUtilisateur == "A") return Forbid();

            return View(new SupprimerUtilisateurViewModel
            {
                Id = utilisateur.Id,
                Nom = utilisateur.UserName ?? "",
                Courriel = utilisateur.Email ?? "",
                Type = utilisateur.TypeUtilisateur,
                NbDvdsProprietaire = await _db.Exemplaires
                    .CountAsync(e => e.NoUtilisateurProprietaire == id)
            });
        }

        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var utilisateur = await _userManager.FindByIdAsync(id.ToString());
            if (utilisateur == null)
            {
                TempData["Erreur"] = "Cet utilisateur n'existe plus.";
                return RedirectToAction(nameof(Index));
            }
            if (utilisateur.TypeUtilisateur == "A") return Forbid();

            int nbDvds = await _db.Exemplaires.CountAsync(e => e.NoUtilisateurProprietaire == id);
            if (nbDvds > 0)
            {
                TempData["Erreur"] = $"« {utilisateur.UserName} » est propriétaire de {nbDvds} DVD(s). " +
                                     "Supprimez ces DVDs avant de supprimer l'utilisateur.";
                return RedirectToAction(nameof(Index));
            }

            string nom = utilisateur.UserName ?? "";

            await using var transaction = await _db.Database.BeginTransactionAsync();
            try
            {
                // Les DVDs qu'il avait empruntés retournent au détenteur précédent / propriétaire
                _db.EmpruntsFilms.RemoveRange(_db.EmpruntsFilms.Where(e => e.NoUtilisateur == id));
                _db.UtilisateursPreferences.RemoveRange(_db.UtilisateursPreferences.Where(p => p.NoUtilisateur == id));
                _db.ValeursPreferences.RemoveRange(_db.ValeursPreferences.Where(p => p.NoUtilisateur == id));

                var films = await _db.Films.Where(f => f.NoUtilisateurMAJ == id).ToListAsync();
                foreach (var film in films)
                    film.NoUtilisateurMAJ = null;

                await _db.SaveChangesAsync();

                var resultat = await _userManager.DeleteAsync(utilisateur);
                if (!resultat.Succeeded)
                {
                    await transaction.RollbackAsync();
                    TempData["Erreur"] = "Suppression impossible : " +
                        string.Join(" ", resultat.Errors.Select(Traduire));
                    return RedirectToAction(nameof(Index));
                }

                await transaction.CommitAsync();
            }
            catch (DbUpdateException)
            {
                await transaction.RollbackAsync();
                TempData["Erreur"] = $"Impossible de supprimer « {nom} ». Réessayez plus tard.";
                return RedirectToAction(nameof(Index));
            }

            TempData["Succes"] = $"L'utilisateur « {nom} » a été supprimé.";
            return RedirectToAction(nameof(Index));
        }

        // ---------------------------------------------------------- OUTILS

        // Le prénom ET le courriel doivent être uniques.
        private async Task ValiderUniciteAsync(UtilisateurFormViewModel model, int? idExclu)
        {
            int exclu = idExclu ?? 0;

            if (!string.IsNullOrWhiteSpace(model.NomUtilisateur))
            {
                string nn = _userManager.NormalizeName(model.NomUtilisateur);
                bool pris = await _db.Utilisateurs.AnyAsync(u => u.Id != exclu && u.NormalizedUserName == nn);
                if (pris)
                    ModelState.AddModelError(nameof(model.NomUtilisateur), "Ce prénom est déjà utilisé.");
            }

            if (!string.IsNullOrWhiteSpace(model.Courriel))
            {
                string ne = _userManager.NormalizeEmail(model.Courriel);
                bool pris = await _db.Utilisateurs.AnyAsync(u => u.Id != exclu && u.NormalizedEmail == ne);
                if (pris)
                    ModelState.AddModelError(nameof(model.Courriel), "Ce courriel est déjà utilisé.");
            }
        }

        private static string Traduire(IdentityError erreur) => erreur.Code switch
        {
            "PasswordTooShort" => "Le mot de passe doit contenir au moins 5 caractères.",
            "PasswordRequiresDigit" => "Le mot de passe doit contenir au moins un chiffre.",
            "DuplicateUserName" => "Ce prénom est déjà utilisé.",
            "DuplicateEmail" => "Ce courriel est déjà utilisé.",
            _ => erreur.Description
        };
    }
}