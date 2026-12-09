using Microsoft.AspNetCore.Mvc.Rendering;
using ProjetFinalWeb.Models;

namespace ProjetFinalWeb.ViewModels
{
    public class OperationFilmViewModel
    {
        public int NoExemplaire { get; set; }
        public Film Film { get; set; } = null!;

        public List<string> Acteurs { get; set; } = new();
        public List<string> Supplements { get; set; } = new();
        public List<string> Langues { get; set; } = new();
        public List<string> SousTitres { get; set; } = new();

        public string NomProprietaire { get; set; } = "";
        public int NoDetenteur { get; set; }
        public string NomDetenteur { get; set; } = "";

        public int NbExemplairesDuFilm { get; set; }

        public int? NoNouveauDetenteur { get; set; }
        public List<SelectListItem> Utilisateurs { get; set; } = new();
    }

    public class NotificationViewModel
    {
        public string Operation { get; set; } = "";
        public string Sujet { get; set; } = "";
        public string Corps { get; set; } = "";
        public List<string> Destinataires { get; set; } = new();
        public int NbEnvoyes { get; set; }
        public int NbEchecs { get; set; }
        public List<string> ErreursEnvoi { get; set; } = new();
    }
}