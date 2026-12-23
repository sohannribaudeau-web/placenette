# PlaceNette

Nettoyeur léger pour Windows 10 et 11. Un seul fichier, `PlaceNette.exe` : rien à installer, rien ne reste actif après la fermeture.

## Installer

Téléchargez `PlaceNette.exe` dans la [dernière version](https://github.com/sohannribaudeau-web/placenette/releases/latest), puis ouvrez-le.
Il se met ensuite à jour tout seul, à la fermeture. Aucune donnée sur votre PC n'est envoyée.

## Le mettre sur un autre PC

Copiez `PlaceNette.exe` (clé USB, Drive…) ou utilisez « Mettre sur un autre PC » dans le logiciel.
Au premier lancement, Windows peut afficher « Windows a protégé votre ordinateur », car le fichier n'est pas signé :
cliquez sur « Informations complémentaires », puis « Exécuter quand même ».

## Ce qui est supprimé, et comment

- Supprimé définitivement : fichiers provisoires, téléchargements interrompus, traces des sites visités, rapports de plantage, contenu de la Corbeille.
- Envoyé à la Corbeille : téléchargements en double, dossiers compressés déjà ouverts, anciens installateurs, et tout ce que vous choisissez dans « Qui prend la place ? », « Gros fichiers » et « Fichiers anciens ».
- Bloqué : Windows, dossiers des programmes et des jeux, réglages des applications et dossiers personnels principaux.

Une confirmation est demandée avant chaque suppression.

## Modifier le logiciel

Le code est dans `src`. `compiler.ps1` recrée l'exécutable avec le compilateur fourni par Windows :

    powershell -ExecutionPolicy Bypass -File compiler.ps1

## Publier une mise à jour

    .\publier.ps1 1.1.0 "Ce qui change"

Le script vérifie que tout compile, puis envoie le code. GitHub fabrique le programme et le publie.
