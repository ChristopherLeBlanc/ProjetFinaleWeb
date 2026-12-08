using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace ProjetFinalWeb.ViewModels
{
    public class ChangerMotDePasseViewModel
    {
        [Required(ErrorMessage = "Le mot de passe actuel est obligatoire.")]
        [DataType(DataType.Password)]
        [Display(Name = "Mot de passe actuel")]
        public string MotDePasseActuel { get; set; } = "";

        [Required(ErrorMessage = "Le nouveau mot de passe est obligatoire.")]
        [StringLength(100, MinimumLength = 5,
            ErrorMessage = "Le mot de passe doit contenir au moins 5 caractères.")]
        [DataType(DataType.Password)]
        [Display(Name = "Nouveau mot de passe")]
        public string NouveauMotDePasse { get; set; } = "";

        [Required(ErrorMessage = "Veuillez confirmer le nouveau mot de passe.")]
        [DataType(DataType.Password)]
        [Compare(nameof(NouveauMotDePasse),
            ErrorMessage = "Les deux mots de passe ne correspondent pas.")]
        [Display(Name = "Confirmation")]
        public string Confirmation { get; set; } = "";
    }

    public class PersonnalisationViewModel
    {
        public string NomUtilisateur { get; set; } = "";
        public string Courriel { get; set; } = "";

        public bool CourrielAjout { get; set; }
        public bool CourrielRetrait { get; set; }
        public bool CourrielAppropriation { get; set; }

        public int NbDvdsParPage { get; set; } = 12;
        public List<SelectListItem> ChoixNbDvds { get; set; } = new();

        public ChangerMotDePasseViewModel MotDePasse { get; set; } = new();
    }
}