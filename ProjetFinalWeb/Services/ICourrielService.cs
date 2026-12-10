namespace ProjetFinalWeb.Services;

public readonly record struct ResultatEnvoiCourriel(string Destinataire, bool Reussi, string? Erreur = null);

public interface ICourrielService
{
    Task<ResultatEnvoiCourriel> EnvoyerAsync(string destinataire, string sujet, string corps);
}