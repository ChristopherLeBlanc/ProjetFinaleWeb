using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace ProjetFinalWeb.ViewModels;

public class CourrielDvdViewModel
{
    public int NoExemplaire { get; set; }
    public string TitreDvd { get; set; } = "";
    public string NomDestinataire { get; set; } = "";
    public string CourrielDestinataire { get; set; } = "";

    [Required(ErrorMessage = "L'objet est obligatoire.")]
    [StringLength(100, ErrorMessage = "L'objet ne doit pas dépasser 100 caractères.")]
    [Display(Name = "Objet")]
    public string Sujet { get; set; } = "";

    [Required(ErrorMessage = "Le message est obligatoire.")]
    [StringLength(2000, ErrorMessage = "Le message ne doit pas dépasser 2000 caractères.")]
    [Display(Name = "Message")]
    public string Corps { get; set; } = "";
}

public class EnvoyerMessageViewModel
{
    public List<SelectListItem> UtilisateursDisponibles { get; set; } = new();

    [Required(ErrorMessage = "Choisissez au moins un destinataire.")]
    [Display(Name = "Destinataires")]
    public List<int> DestinatairesIds { get; set; } = new();

    [Required(ErrorMessage = "L'objet est obligatoire.")]
    [StringLength(100)]
    [Display(Name = "Objet")]
    public string Sujet { get; set; } = "";

    [Required(ErrorMessage = "Le message est obligatoire.")]
    [StringLength(2000)]
    [Display(Name = "Message")]
    public string Corps { get; set; } = "";
}