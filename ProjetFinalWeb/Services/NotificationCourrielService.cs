using Microsoft.EntityFrameworkCore;
using ProjetFinalWeb.Models;
using ProjetFinalWeb.ViewModels;

namespace ProjetFinalWeb.Services;

public class NotificationCourrielService
{
    private readonly FilmsDbContext _db;
    private readonly ICourrielService _courriel;

    public NotificationCourrielService(FilmsDbContext db, ICourrielService courriel)
    {
        _db = db;
        _courriel = courriel;
    }

    public async Task<NotificationViewModel> NotifierParPreferenceAsync(
        string operation, int noPreference, string sujet, string corps)
    {
        var destinataires = await (
                from up in _db.UtilisateursPreferences
                join u in _db.Utilisateurs on up.NoUtilisateur equals u.Id
                where up.NoPreference == noPreference && u.Email != null && u.Email != ""
                orderby u.Email
                select u.Email!)
            .Distinct()
            .ToListAsync();

        return await EnvoyerNotificationAsync(operation, sujet, corps, destinataires);
    }

    public Task<NotificationViewModel> EnvoyerNotificationAsync(
        string operation, string sujet, string corps, IReadOnlyList<string> destinataires)
        => ConstruireEtEnvoyerAsync(operation, sujet, corps, destinataires);

    private async Task<NotificationViewModel> ConstruireEtEnvoyerAsync(
        string operation, string sujet, string corps, IReadOnlyList<string> destinataires)
    {
        var modele = new NotificationViewModel
        {
            Operation = operation,
            Sujet = sujet,
            Corps = corps,
            Destinataires = destinataires.ToList()
        };

        if (!destinataires.Any())
            return modele;

        foreach (string email in destinataires)
        {
            var resultat = await _courriel.EnvoyerAsync(email, sujet, corps);
            if (resultat.Reussi)
                modele.NbEnvoyes++;
            else
            {
                modele.NbEchecs++;
                modele.ErreursEnvoi.Add($"{email} : {resultat.Erreur}");
            }
        }

        return modele;
    }
}