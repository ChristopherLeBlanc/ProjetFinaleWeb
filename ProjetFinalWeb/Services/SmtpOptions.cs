namespace ProjetFinalWeb.Services;

public class SmtpOptions
{
    public const string Section = "Smtp";

    public string Hote { get; set; } = "";
    public int Port { get; set; } = 587;
    public string Utilisateur { get; set; } = "";
    public string MotDePasse { get; set; } = "";
    public string Expediteur { get; set; } = "";
    public bool UtiliserSsl { get; set; } = true;
}