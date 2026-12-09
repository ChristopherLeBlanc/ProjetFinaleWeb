using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using ProjetFinalWeb.Models;
using ProjetFinalWeb.Services;
using ProjetFinalWeb.ViewModels;

namespace ProjetFinalWeb.Controllers
{
    public class FilmsController : Controller
    {
        private const int NoPreferenceTaillePage = 7;
        private const int TaillePageParDefaut = 12;

        private const int FacteurExemplaire = 100;

        private readonly FilmsDbContext _db;
        private readonly NotificationCourrielService _notifications;

        public FilmsController(FilmsDbContext db, NotificationCourrielService notifications)
        {
            _db = db;
            _notifications = notifications;
        }


        // CE QUI AFFICHE LA LISTE DES DVDS
        [HttpGet]
        public async Task<IActionResult> Index(string tri = "titre", string? recherche = null, int page = 1)
        {
            int noUtilisateur = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            int taillePage = await ObtenirTaillePageAsync(noUtilisateur);

            var exemplaires =
                from e in _db.Exemplaires
                join f in _db.Films on e.NoExemplaire / FacteurExemplaire equals f.NoFilm
                select new
                {
                    e.NoExemplaire,
                    f.Titre,
                    f.TitreOriginal,
                    f.ImagePochette,
                    NoDetenteur = e.Emprunts
                        .OrderByDescending(x => x.DateEmprunt)
                        .Select(x => (int?)x.NoUtilisateur)
                        .FirstOrDefault() ?? e.NoUtilisateurProprietaire
                };

            var requete =
                from x in exemplaires
                join u in _db.Utilisateurs on x.NoDetenteur equals u.Id
                select new
                {
                    x.NoExemplaire,
                    x.Titre,
                    x.TitreOriginal,
                    x.ImagePochette,
                    x.NoDetenteur,
                    NomDetenteur = u.UserName ?? ""
                };

            if (!string.IsNullOrWhiteSpace(recherche))
            {
                string r = recherche.Trim();
                requete = requete.Where(x => x.Titre.Contains(r)
                                          || (x.TitreOriginal != null && x.TitreOriginal.Contains(r)));
            }

            requete = tri switch
            {
                "nom" => requete.OrderBy(x => x.NomDetenteur).ThenBy(x => x.NoExemplaire),
                "nom-titre" => requete.OrderBy(x => x.NomDetenteur).ThenBy(x => x.Titre),
                _ => requete.OrderBy(x => x.Titre).ThenBy(x => x.NoExemplaire)
            };
            if (tri != "nom" && tri != "nom-titre") tri = "titre";

            int total = await requete.CountAsync();
            int nbPages = Math.Max(1, (int)Math.Ceiling(total / (double)taillePage));
            page = Math.Clamp(page, 1, nbPages);

            var films = await requete
                .Skip((page - 1) * taillePage)
                .Take(taillePage)
                .Select(x => new FilmListeItem
                {
                    NoExemplaire = x.NoExemplaire,
                    Titre = x.Titre,
                    ImagePochette = x.ImagePochette,
                    NomEmprunteur = x.NomDetenteur,
                    EstEnMain = x.NoDetenteur == noUtilisateur
                })
                .ToListAsync();

            for (int i = 0; i < films.Count; i++)
                films[i].Numero = (page - 1) * taillePage + i + 1;

            return View(new FilmsListeViewModel
            {
                Films = films,
                Page = page,
                NbPages = nbPages,
                TaillePage = taillePage,
                Total = total,
                Tri = tri,
                Recherche = recherche
            });
        }

        // DVDs en main de l'utilisateur connecté (membre 3)
        [HttpGet]
        public async Task<IActionResult> EnMain(string tri = "titre", int page = 1)
        {
            int noUtilisateur = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            int taillePage = await ObtenirTaillePageAsync(noUtilisateur);

            var exemplaires =
                from e in _db.Exemplaires
                join f in _db.Films on e.NoExemplaire / FacteurExemplaire equals f.NoFilm
                select new
                {
                    e.NoExemplaire,
                    f.Titre,
                    f.ImagePochette,
                    NoDetenteur = e.Emprunts
                        .OrderByDescending(x => x.DateEmprunt)
                        .Select(x => (int?)x.NoUtilisateur)
                        .FirstOrDefault() ?? e.NoUtilisateurProprietaire
                };

            var requete = exemplaires
                .Where(x => x.NoDetenteur == noUtilisateur)
                .OrderBy(x => x.Titre)
                .ThenBy(x => x.NoExemplaire);

            tri = "titre";

            int total = await requete.CountAsync();
            int nbPages = Math.Max(1, (int)Math.Ceiling(total / (double)taillePage));
            page = Math.Clamp(page, 1, nbPages);

            string nomConnecte = User.Identity?.Name ?? "";

            var pageBrute = await requete
                .Skip((page - 1) * taillePage)
                .Take(taillePage)
                .Select(x => new { x.NoExemplaire, x.Titre, x.ImagePochette })
                .ToListAsync();

            var films = pageBrute.Select(x => new FilmListeItem
            {
                NoExemplaire = x.NoExemplaire,
                Titre = x.Titre,
                ImagePochette = x.ImagePochette,
                NomEmprunteur = nomConnecte,
                EstEnMain = true
            }).ToList();

            for (int i = 0; i < films.Count; i++)
                films[i].Numero = (page - 1) * taillePage + i + 1;

            return View("MesFilms", new FilmsListeViewModel
            {
                Films = films,
                Page = page,
                NbPages = nbPages,
                TaillePage = taillePage,
                Total = total,
                Tri = tri
            });
        }

        private async Task<int> ObtenirTaillePageAsync(int noUtilisateur)
        {
            string? valeur = await _db.ValeursPreferences
                .Where(v => v.NoUtilisateur == noUtilisateur && v.NoPreference == NoPreferenceTaillePage)
                .Select(v => v.Valeur)
                .FirstOrDefaultAsync();

            return int.TryParse(valeur, out int n) && n >= 6 && n <= 99 ? n : TaillePageParDefaut;
        }



        // POUR VOIR LES DETAILS D'UN DVD
        [HttpGet]
        public async Task<IActionResult> Details(int id)
        {
            var exemplaire = await _db.Exemplaires
                .Include(e => e.Proprietaire)
                .Include(e => e.Emprunts)
                .FirstOrDefaultAsync(e => e.NoExemplaire == id);

            if (exemplaire == null)
                return NotFound();

            int noFilm = exemplaire.NoExemplaire / FacteurExemplaire;

            var film = await _db.Films
                .Include(f => f.CategorieInfo)
                .Include(f => f.FormatInfo)
                .Include(f => f.Producteur)
                .Include(f => f.Realisateur)
                .Include(f => f.UtilisateurMAJ)
                .FirstOrDefaultAsync(f => f.NoFilm == noFilm);

            if (film == null)
                return NotFound();

            int noDetenteur = exemplaire.Emprunts
                .OrderByDescending(e => e.DateEmprunt)
                .Select(e => (int?)e.NoUtilisateur)
                .FirstOrDefault()
                ?? exemplaire.NoUtilisateurProprietaire;

            var detenteur = await _db.Utilisateurs
                .FirstOrDefaultAsync(u => u.Id == noDetenteur);

            ViewBag.Acteurs = await _db.FilmsActeurs
                .Where(x => x.NoFilm == noFilm)
                .Select(x => x.Acteur!.Nom)
                .OrderBy(n => n)
                .Take(3)
                .ToListAsync();

            ViewBag.Supplements = await _db.FilmsSupplements
                .Where(x => x.NoFilm == noFilm)
                .Select(x => x.Supplement!.Description)
                .OrderBy(n => n)
                .Take(3)
                .ToListAsync();

            ViewBag.Langues = await _db.FilmsLangues
                .Where(x => x.NoFilm == noFilm)
                .Select(x => x.Langue!.Nom)
                .OrderBy(n => n)
                .ToListAsync();

            ViewBag.SousTitres = await _db.FilmsSousTitres
                .Where(x => x.NoFilm == noFilm)
                .Select(x => x.SousTitre!.LangueSousTitre)
                .OrderBy(n => n)
                .ToListAsync();

            ViewBag.NoExemplaire = exemplaire.NoExemplaire;
            ViewBag.Proprietaire = exemplaire.Proprietaire;
            ViewBag.Detenteur = detenteur;

            return View(film);
        }



        // POUR VOIR LES DVD D'UN AUTRE UTIL
        [HttpGet]
        public async Task<IActionResult> AutreUtilisateur(int id, int page = 1)
        {
            int noUtilisateur = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

            var autre = await _db.Utilisateurs.FirstOrDefaultAsync(u => u.Id == id);
            if (autre == null)
                return NotFound();

            int taillePage = await ObtenirTaillePageAsync(noUtilisateur);

            var requete =
                from e in _db.Exemplaires
                join f in _db.Films on e.NoExemplaire / FacteurExemplaire equals f.NoFilm
                select new
                {
                    e.NoExemplaire,
                    f.Titre,
                    f.ImagePochette,
                    NoDetenteur = e.Emprunts
                        .OrderByDescending(x => x.DateEmprunt)
                        .Select(x => (int?)x.NoUtilisateur)
                        .FirstOrDefault() ?? e.NoUtilisateurProprietaire
                };

            // Seulement les DVDs que l'utilisateur choisi a en main
            var dvdsDeLautre = requete.Where(x => x.NoDetenteur == id);

            int total = await dvdsDeLautre.CountAsync();
            int nbPages = Math.Max(1, (int)Math.Ceiling(total / (double)taillePage));
            page = Math.Clamp(page, 1, nbPages);

            var films = await dvdsDeLautre
                .OrderBy(x => x.Titre)
                .ThenBy(x => x.NoExemplaire)
                .Skip((page - 1) * taillePage)
                .Take(taillePage)
                .Select(x => new FilmListeItem
                {
                    NoExemplaire = x.NoExemplaire,
                    Titre = x.Titre,
                    ImagePochette = x.ImagePochette,
                    NomEmprunteur = autre.UserName ?? "",
                    EstEnMain = x.NoDetenteur == noUtilisateur
                })
                .ToListAsync();

            for (int i = 0; i < films.Count; i++)
                films[i].Numero = (page - 1) * taillePage + i + 1;

            ViewBag.NoUtilisateurChoisi = id;
            ViewBag.NomUtilisateurChoisi = autre.UserName;
            ViewBag.Page = page;
            ViewBag.NbPages = nbPages;
            ViewBag.Total = total;
            ViewBag.Utilisateurs = await _db.Utilisateurs
                .Where(u => u.TypeUtilisateur != "A" && u.Id != noUtilisateur)
                .OrderBy(u => u.UserName)
                .ToListAsync();

            return View(films);
        }
        public IActionResult Modifier(int id) => View("AVenir");

        [HttpGet]
        public async Task<IActionResult> Courriel(int id)
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out int utilisateurId))
                return Challenge();

            var infos = await InfosDestinataireDvdAsync(id, utilisateurId);
            if (infos == null)
                return NotFound();

            if (infos.EstEnMain)
                return Forbid();

            return View(new CourrielDvdViewModel
            {
                NoExemplaire = id,
                TitreDvd = infos.Titre,
                NomDestinataire = infos.NomDetenteur,
                CourrielDestinataire = infos.EmailDetenteur,
                Sujet = $"Message concernant le DVD « {infos.Titre} »"
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Courriel(CourrielDvdViewModel modele)
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out int utilisateurId))
                return Challenge();

            var infos = await InfosDestinataireDvdAsync(modele.NoExemplaire, utilisateurId);
            if (infos == null)
                return NotFound();

            if (infos.EstEnMain)
                return Forbid();

            modele.TitreDvd = infos.Titre;
            modele.NomDestinataire = infos.NomDetenteur;
            modele.CourrielDestinataire = infos.EmailDetenteur;

            if (!ModelState.IsValid)
                return View(modele);

            var notification = await _notifications.EnvoyerNotificationAsync(
                operation: "Courriel à un détenteur",
                sujet: modele.Sujet.Trim(),
                corps: modele.Corps.Trim(),
                destinataires: new List<string> { infos.EmailDetenteur });

            TempData["Notification"] = JsonSerializer.Serialize(notification);
            if (notification.NbEnvoyes > 0)
                TempData["Succes"] = $"Courriel envoyé à {infos.NomDetenteur}.";
            else if (notification.Destinataires.Count == 0)
                TempData["Erreur"] = "Ce destinataire n'a pas d'adresse courriel.";
            else
                TempData["Erreur"] = "L'envoi du courriel a échoué.";

            return RedirectToAction("Notification", "OperationsFilms");
        }

        [HttpGet]
        public async Task<IActionResult> EnvoyerMessage()
        {
            int? exclu = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out int uid) ? uid : null;
            var modele = new EnvoyerMessageViewModel
            {
                UtilisateursDisponibles = await ListeUtilisateursCourrielAsync(exclu)
            };
            return View(modele);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EnvoyerMessage(EnvoyerMessageViewModel modele)
        {
            int? exclu = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out int uid) ? uid : null;
            modele.UtilisateursDisponibles = await ListeUtilisateursCourrielAsync(exclu);

            if (modele.DestinatairesIds == null || modele.DestinatairesIds.Count == 0)
                ModelState.AddModelError(nameof(modele.DestinatairesIds),
                    "Choisissez au moins un destinataire.");

            if (!ModelState.IsValid)
                return View(modele);

            var ids = modele.DestinatairesIds ?? new List<int>();
            var courriels = await _db.Utilisateurs.AsNoTracking()
                .Where(u => ids.Contains(u.Id) && u.Email != null && u.Email != "")
                .Select(u => u.Email!)
                .Distinct()
                .ToListAsync();

            var notification = await _notifications.EnvoyerNotificationAsync(
                operation: "Message aux utilisateurs",
                sujet: modele.Sujet.Trim(),
                corps: modele.Corps.Trim(),
                destinataires: courriels);

            TempData["Notification"] = JsonSerializer.Serialize(notification);
            if (notification.NbEnvoyes > 0)
                TempData["Succes"] = $"{notification.NbEnvoyes} courriel(s) envoyé(s).";
            if (notification.NbEchecs > 0)
                TempData["Erreur"] = $"{notification.NbEchecs} envoi(s) en échec.";

            return RedirectToAction("Notification", "OperationsFilms");
        }

        private async Task<List<SelectListItem>> ListeUtilisateursCourrielAsync(int? exclureId)
        {
            var requete = _db.Utilisateurs.AsNoTracking()
                .Where(u => u.TypeUtilisateur != "A" && u.Email != null && u.Email != "");

            if (exclureId.HasValue)
                requete = requete.Where(u => u.Id != exclureId.Value);

            return await requete
                .OrderBy(u => u.UserName)
                .Select(u => new SelectListItem($"{u.UserName} ({u.Email})", u.Id.ToString()))
                .ToListAsync();
        }

        private sealed record InfosCourrielDvd(string Titre, string NomDetenteur, string EmailDetenteur, bool EstEnMain);

        private async Task<InfosCourrielDvd?> InfosDestinataireDvdAsync(int noExemplaire, int utilisateurConnecte)
        {
            var exemplaire = await _db.Exemplaires.AsNoTracking()
                .FirstOrDefaultAsync(e => e.NoExemplaire == noExemplaire);
            if (exemplaire == null)
                return null;

            int noFilm = noExemplaire / FacteurExemplaire;
            var film = await _db.Films.AsNoTracking()
                .FirstOrDefaultAsync(f => f.NoFilm == noFilm);
            if (film == null)
                return null;

            int detenteur = await _db.EmpruntsFilms.AsNoTracking()
                .Where(e => e.NoExemplaire == noExemplaire)
                .OrderByDescending(e => e.DateEmprunt)
                .Select(e => (int?)e.NoUtilisateur)
                .FirstOrDefaultAsync() ?? exemplaire.NoUtilisateurProprietaire;

            var utilisateur = await _db.Utilisateurs.AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == detenteur);
            if (utilisateur == null || string.IsNullOrWhiteSpace(utilisateur.Email))
                return null;

            return new InfosCourrielDvd(
                film.Titre,
                utilisateur.UserName ?? "",
                utilisateur.Email,
                detenteur == utilisateurConnecte);
        }
    }
}