using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace ProjetFinalWeb.Services;

public class CourrielService : ICourrielService
{
    private readonly SmtpOptions _options;
    private readonly ILogger<CourrielService> _logger;

    public CourrielService(IOptions<SmtpOptions> options, ILogger<CourrielService> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task<ResultatEnvoiCourriel> EnvoyerAsync(string destinataire, string sujet, string corps)
    {
        if (string.IsNullOrWhiteSpace(destinataire))
            return new ResultatEnvoiCourriel(destinataire, false, "Adresse courriel vide.");

        if (string.IsNullOrWhiteSpace(_options.Hote) || string.IsNullOrWhiteSpace(_options.Expediteur))
            return new ResultatEnvoiCourriel(destinataire, false,
                "Configuration SMTP incomplète (Hôte ou Expéditeur manquant).");

        try
        {
            var message = new MimeMessage();
            message.From.Add(MailboxAddress.Parse(_options.Expediteur));
            message.To.Add(MailboxAddress.Parse(destinataire.Trim()));
            message.Subject = sujet;
            message.Body = new TextPart("plain") { Text = corps };

            using var client = new SmtpClient();
            var securite = _options.UtiliserSsl
                ? SecureSocketOptions.StartTls
                : SecureSocketOptions.Auto;

            await client.ConnectAsync(_options.Hote, _options.Port, securite);

            if (!string.IsNullOrWhiteSpace(_options.Utilisateur))
                await client.AuthenticateAsync(_options.Utilisateur, _options.MotDePasse);

            await client.SendAsync(message);
            await client.DisconnectAsync(true);

            return new ResultatEnvoiCourriel(destinataire, true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Échec d'envoi vers {Destinataire}", destinataire);
            return new ResultatEnvoiCourriel(destinataire, false, ex.Message);
        }
    }
}