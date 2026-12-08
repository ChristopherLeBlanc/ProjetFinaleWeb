using System.ComponentModel.DataAnnotations;

namespace ProjetFinalWeb.ViewModels
{
    public class UtilisateurLigneViewModel
    {
        public int Numero { get; set; }
        public int Id { get; set; }
        public string Nom { get; set; } = "";
        public string Courriel { get; set; } = "";
        public string Type { get; set; } = "U";
        public int NbDvdsProprietaire { get; set; }
    }

    public class UtilisateurFormViewModel
    {
        public int Id { get; set; }
        public bool EstCreation { get; set; }

        [Required(ErrorMessage = "Le nom d'utilisateur est obligatoire.")]
        [StringLength(10, MinimumLength = 2,
            ErrorMessage = "Le nom doit contenir entre 2 et 10 caractères.")]
        [RegularExpression(@"^\p{L}[\p{L}-]*\p{L}$",
            ErrorMessage = "Le nom doit débuter et se terminer par une lettre (tiret permis).")]
        [Display(Name = "Prénom (identifiant)")]
        public string NomUtilisateur { get; set; } = "";

        [Required(ErrorMessage = "Le courriel est obligatoire.")]
        [StringLength(50, ErrorMessage = "Le courriel ne doit pas dépasser 50 caractères.")]
        [EmailAddress(ErrorMessage = "Le format du courriel est invalide.")]
        [Display(Name = "Courriel")]
        public string Courriel { get; set; } = "";

        [Required(ErrorMessage = "Le type est obligatoire.")]
        [RegularExpression("^[SU]$", ErrorMessage = "Type invalide.")]
        [Display(Name = "Type d'utilisateur")]
        public string TypeUtilisateur { get; set; } = "U";

        [DataType(DataType.Password)]
        [Display(Name = "Mot de passe")]
        public string? MotDePasse { get; set; }

        [DataType(DataType.Password)]
        [Compare(nameof(MotDePasse), ErrorMessage = "Les deux mots de passe ne correspondent pas.")]
        [Display(Name = "Confirmation du mot de passe")]
        public string? Confirmation { get; set; }
    }

    public class SupprimerUtilisateurViewModel
    {
        public int Id { get; set; }
        public string Nom { get; set; } = "";
        public string Courriel { get; set; } = "";
        public string Type { get; set; } = "U";
        public int NbDvdsProprietaire { get; set; }
    }
}