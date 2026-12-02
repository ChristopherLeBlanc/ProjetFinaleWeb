using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace ProjetFinalWeb.ViewModels
{
    public class FilmFormViewModel
    {
        // Le formulaire Modifier reçoit un NoExemplaire, pas un NoFilm.
        public int NoExemplaire { get; set; }

        [Required(ErrorMessage = "Le titre français est obligatoire.")]
        [StringLength(50, ErrorMessage = "Le titre ne doit pas dépasser 50 caractères.")]
        [Display(Name = "Titre français")]
        public string Titre { get; set; } = "";

        [StringLength(50)]
        [Display(Name = "Titre original")]
        public string? TitreOriginal { get; set; }

        [Range(1000, 9999, ErrorMessage = "Entrez une année valide (4 chiffres).")]
        [Display(Name = "Année de sortie")]
        public int? AnneeSortie { get; set; }

        [Display(Name = "Catégorie")]
        public int? Categorie { get; set; }

        [Display(Name = "Format")]
        public int? Format { get; set; }

        [Display(Name = "Producteur")]
        public int? NoProducteur { get; set; }

        [Display(Name = "Réalisateur")]
        public int? NoRealisateur { get; set; }

        [Range(1, 9999)]
        [Display(Name = "Durée (minutes)")]
        public int? DureeMinutes { get; set; }

        [Range(1, 99)]
        [Display(Name = "Nombre de disques")]
        public int? NbDisques { get; set; }

        [StringLength(500)]
        [Display(Name = "Résumé")]
        public string? Resume { get; set; }

        [StringLength(50)]
        [Display(Name = "Chemin de la pochette")]
        public string? ImagePochette { get; set; }

        [Display(Name = "Film original ?")]
        public bool? FilmOriginal { get; set; }

        [Display(Name = "Version étendue ?")]
        public bool? VersionEtendue { get; set; }

        [ValidateNever]
        public List<SelectListItem> Categories { get; set; } = new();
        [ValidateNever]
        public List<SelectListItem> Formats { get; set; } = new();
        [ValidateNever]
        public List<SelectListItem> Producteurs { get; set; } = new();
        [ValidateNever]
        public List<SelectListItem> Realisateurs { get; set; } = new();
    }
}
