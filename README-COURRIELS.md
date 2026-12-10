# Courriels (MailKit + Gmail du projet)

**Expéditeur SMTP :** `nankapmarieange@gmail.com` (compte dédié aux tests / démo du projet).

## Configuration sur un poste (prof ou étudiant)

1. Ouvrir le projet dans **Visual Studio 2026**, profil **F5** (Development).
2. Clic droit sur **ProjetFinalWeb** → **Gérer les secrets utilisateur**.
3. Ajouter **uniquement** le mot de passe d’application Google (voir remise Moodle / équipe — **jamais sur GitHub**) :

```json
{
  "Smtp": {
    "MotDePasse": "xxxx xxxx xxxx xxxx"
  }
}
```

Ou : `dotnet user-secrets set "Smtp:MotDePasse" "xxxx xxxx xxxx xxxx"` dans le dossier `ProjetFinalWeb`.

## Créer le mot de passe d’application Gmail

Ce n’est **pas** le mot de passe que tu utilises pour te connecter à Google.

1. Compte Google → **Sécurité** → **Validation en deux étapes** (activée).
2. **Mots de passe des applications** → créer un mot de passe pour « Courrier » / « Windows ».
3. Copier les **16 caractères** dans `Smtp:MotDePasse` (secrets utilisateur).

Paramètres déjà dans `appsettings.json` : `smtp.gmail.com`, port **587**, SSL activé.

## Tests rapides

- Connexion `chris` / `11111`
- Menu **Envoyer un courriel** ou bouton **Courriel** sur un DVD
- Page **Notification** : succès SMTP
- Vérifier la boîte du destinataire (et pourriels)

## Fichiers principaux

- `Services/CourrielService.cs`, `NotificationCourrielService.cs`
- `Controllers/FilmsController.cs` (Courriel, EnvoyerMessage)
- `OperationsFilmsController`, `GestionFilmsController`, `AdminUtilisateursController`