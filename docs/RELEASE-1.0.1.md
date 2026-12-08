## PetTracker Aion v1.0.1

Correctifs de détection des personnages et de fermeture du tracker.

### Changements

- Conservation du premier paquet d'une nouvelle connexion et des identités en
  attente d'association, y compris lors d'un changement de personnage.
- Reconnaissance des personnages déjà associés avec leur serveur. Les inconnus
  nécessitent un lien explicite : aucune appartenance à un compte n'est déduite
  depuis un nom ou un identifiant temporaire.
- Protection des collections entre comptes et lors des changements sur un même
  flux réseau ; refus des demandes d'association devenues périmées.
- La croix du tracker ferme maintenant l'application et la capture après sauvegarde.
  Le masquage temporaire reste accessible dans le menu près de l'horloge.
- Diagnostics de connexion limités aux champs autorisés, sans nom de personnage,
  chemin privé ou octet réseau brut dans les rapports partageables.

### Installation

1. Quitter les anciennes copies, y compris l'édition de test, avant l'installation.
2. Télécharger et lancer **PetTrackerAion-1.0.1-Setup.exe**.
3. Lancer PetTracker Aion avant de connecter le personnage dans AION 2. Si le jeu
   est déjà connecté, revenir à la sélection des personnages puis se reconnecter.
4. Pour un nouvel alt, utiliser **Settings → Account → Manage accounts** et le lier
   uniquement à son compte de jeu. Un autre compte garde une collection séparée.

Les données de la V1 restent dans `%LOCALAPPDATA%\PetTrackerAion`. L'édition de test
utilise `%LOCALAPPDATA%\PetTrackerAion-Test` ; ses données restent séparées et ne
sont pas importées automatiquement.

Windows x64, .NET inclus. **Npcap est nécessaire et n'est pas inclus** :
[téléchargement officiel](https://npcap.com/#download).
L'installateur n'est pas signé Authenticode. Aucun canal de mise à jour automatique
du projet d'origine n'est embarqué.

### Fichiers et vérification

- `PetTrackerAion-1.0.1-Setup.exe` : installateur.
- `PetTrackerAion-1.0.1-win-x64.zip` : version portable, à extraire entièrement.
- `PetTrackerAion-1.0.1-source.zip` : sources correspondantes, licences et notices.
- `SHA256SUMS.txt` : empreintes des trois fichiers.

Les suites Windows, les contrôles de fermeture et les empreintes du paquet sont
vérifiés avant publication. Le protocole reste limité aux formes actuellement
prises en charge ; cela ne garantit pas toutes les régions, versions du jeu ou
configurations réseau. Application non officielle, sans approbation de NCSOFT.

Code sous GPL-3.0-only ; droits distincts sur les ressources de jeu. Les licences
et attributions tierces sont conservées.
