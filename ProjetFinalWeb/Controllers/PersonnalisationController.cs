using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using ProjetFinalWeb.Models;
using ProjetFinalWeb.ViewModels;

namespace ProjetFinalWeb.Controllers
{
    [Authorize]
    public class PersonnalisationController : Controller
    {
        // Numéros dans la table Preferences (vérifie le 3 dans ta BD)
        public const int PrefCourrielAjout = 3;
        public const int PrefCourrielAppropriation = 4;
        public const int PrefCourrielSuppression = 5;
        public const int PrefTaillePage = 7;

        private const int TaillePageParDefaut = 12;

        private readonly FilmsDbContext _db;
        private readonly UserManager<Utilisateur> _userManager;
        private readonly SignInManager<Utilisateur> _signInManager;

        public PersonnalisationController(
            FilmsDbContext db,
            UserManager<Utilisateur> userManager,
            SignInManager<Utilisateur> signInManager)
        {
            _db = db;
            _userManager = userManager;
            _signInManager = signInManager;
        }

        // Crée les valeurs par défaut (3 courriels actifs + 12 par page)
        // si l'utilisateur n'a jamais été initialisé.
        public static async Task InitialiserParDefautAsync(FilmsDbContext db, int noUtilisateur)
        {
            bool dejaInitialise = await db.ValeursPreferences.AnyAsync(v =>
                v.NoUtilisateur == noUtilisateur && v.NoPreference == PrefTaillePage);
            if (dejaInitialise) return;

            foreach (int noPref in new[] { PrefCourrielAjout, PrefCourrielSuppression, PrefCourrielAppropriation })
            {
                bool existe = await db.UtilisateursPreferences.AnyAsync(up =>
                    up.NoUtilisateur == noUtilisateur && up.NoPreference == noPref);
                if (!existe)
                {
                    db.UtilisateursPreferences.Add(new UtilisateursPreference
                    {
                        NoUtilisateur = noUtilisateur,
                        NoPreference = noPref
                    });
                }
            }

            db.ValeursPreferences.Add(new ValeurPreference
            {
                NoUtilisateur = noUtilisateur,
                NoPreference = PrefTaillePage,
                Valeur = TaillePageParDefaut.ToString()
            });

            await db.SaveChangesAsync();
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            if (User.IsInRole("Administrateur"))
                return Forbid();

            var utilisateur = await _userManager.GetUserAsync(User);
            if (utilisateur == null) return Challenge();

            await InitialiserParDefautAsync(_db, utilisateur.Id);
            return View(await ConstruireModeleAsync(utilisateur));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Preferences(
            bool courrielAjout, bool courrielRetrait, bool courrielAppropriation, int nbDvdsParPage)
        {
            if (User.IsInRole("Administrateur"))
                return Forbid();

            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out int noUtilisateur))
                return Challenge();

            if (nbDvdsParPage < 6 || nbDvdsParPage > 99)
            {
                TempData["Erreur"] = "Le nombre de DVDs par page doit être entre 6 et 99.";
                return RedirectToAction(nameof(Index));
            }

            await InitialiserParDefautAsync(_db, noUtilisateur);

            await DefinirCourrielAsync(noUtilisateur, PrefCourrielAjout, courrielAjout);
            await DefinirCourrielAsync(noUtilisateur, PrefCourrielSuppression, courrielRetrait);
            await DefinirCourrielAsync(noUtilisateur, PrefCourrielAppropriation, courrielAppropriation);

            var valeur = await _db.ValeursPreferences.FirstOrDefaultAsync(v =>
                v.NoUtilisateur == noUtilisateur && v.NoPreference == PrefTaillePage);
            if (valeur == null)
            {
                _db.ValeursPreferences.Add(new ValeurPreference
                {
                    NoUtilisateur = noUtilisateur,
                    NoPreference = PrefTaillePage,
                    Valeur = nbDvdsParPage.ToString()
                });
            }
            else
            {
                valeur.Valeur = nbDvdsParPage.ToString();
            }

            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                TempData["Erreur"] = "Impossible d'enregistrer vos préférences. Réessayez plus tard.";
                return RedirectToAction(nameof(Index));
            }

            TempData["Succes"] = "Vos préférences ont été enregistrées.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangerMotDePasse(
            [Bind(Prefix = "MotDePasse")] ChangerMotDePasseViewModel mdp)
        {
            if (User.IsInRole("Administrateur"))
                return Forbid();

            var utilisateur = await _userManager.GetUserAsync(User);
            if (utilisateur == null) return Challenge();

            if (!ModelState.IsValid)
                return View("Index", await ConstruireModeleAsync(utilisateur));

            var resultat = await _userManager.ChangePasswordAsync(
                utilisateur, mdp.MotDePasseActuel, mdp.NouveauMotDePasse);

            if (!resultat.Succeeded)
            {
                foreach (var erreur in resultat.Errors)
                    ModelState.AddModelError("", Traduire(erreur));

                return View("Index", await ConstruireModeleAsync(utilisateur));
            }

            // Le changement de mot de passe invalide le cookie : on reconnecte l'utilisateur.
            string role = utilisateur.TypeUtilisateur switch
            {
                "A" => "Administrateur",
                "S" => "SuperUtilisateur",
                _ => "Utilisateur"
            };

            await _signInManager.SignInWithClaimsAsync(
                utilisateur,
                isPersistent: false,
                new[] { new Claim(ClaimTypes.Role, role) });

            TempData["Succes"] = "Votre mot de passe a été modifié.";
            return RedirectToAction(nameof(Index));
        }

        // -------------------------------------------------------------

        private async Task DefinirCourrielAsync(int noUtilisateur, int noPreference, bool actif)
        {
            var ligne = await _db.UtilisateursPreferences.FirstOrDefaultAsync(up =>
                up.NoUtilisateur == noUtilisateur && up.NoPreference == noPreference);

            if (actif && ligne == null)
            {
                _db.UtilisateursPreferences.Add(new UtilisateursPreference
                {
                    NoUtilisateur = noUtilisateur,
                    NoPreference = noPreference
                });
            }
            else if (!actif && ligne != null)
            {
                _db.UtilisateursPreferences.Remove(ligne);
            }
        }

        private async Task<PersonnalisationViewModel> ConstruireModeleAsync(Utilisateur utilisateur)
        {
            var prefsActives = await _db.UtilisateursPreferences
                .Where(up => up.NoUtilisateur == utilisateur.Id)
                .Select(up => up.NoPreference)
                .ToListAsync();

            string? valeur = await _db.ValeursPreferences
                .Where(v => v.NoUtilisateur == utilisateur.Id && v.NoPreference == PrefTaillePage)
                .Select(v => v.Valeur)
                .FirstOrDefaultAsync();

            int nb = int.TryParse(valeur, out int n) && n >= 6 && n <= 99 ? n : TaillePageParDefaut;

            // 6, 9, 12, ... 99 (incrément de 3)
            var choix = new List<SelectListItem>();
            for (int i = 6; i <= 99; i += 3)
                choix.Add(new SelectListItem(i.ToString(), i.ToString(), i == nb));

            return new PersonnalisationViewModel
            {
                NomUtilisateur = utilisateur.UserName ?? "",
                Courriel = utilisateur.Email ?? "",
                CourrielAjout = prefsActives.Contains(PrefCourrielAjout),
                CourrielRetrait = prefsActives.Contains(PrefCourrielSuppression),
                CourrielAppropriation = prefsActives.Contains(PrefCourrielAppropriation),
                NbDvdsParPage = nb,
                ChoixNbDvds = choix
            };
        }

        private static string Traduire(IdentityError erreur) => erreur.Code switch
        {
            "PasswordMismatch" => "Le mot de passe actuel est incorrect.",
            "PasswordTooShort" => "Le mot de passe doit contenir au moins 5 caractères.",
            "PasswordRequiresDigit" => "Le mot de passe doit contenir au moins un chiffre.",
            _ => erreur.Description
        };
    }
}