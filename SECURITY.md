# Sécurité / Security

## Signalement privé

Utilisez **Security → Report a vulnerability** dans le [dépôt source](https://github.com/fasquelle59-oss/difew-overlay/security/advisories/new). Évitez les tickets publics pour les failles non corrigées. Pour une régression ordinaire, ouvrez un ticket avec un exemple fictif.

Indiquez la version, le composant, l’impact observé et les conditions de reproduction. Supprimez les jetons, clés, adresses personnelles et données de joueurs. Les journaux complets et les replays réels restent sur votre machine. Si vous pensez qu’un secret vous appartenant a fuité, contactez son émetteur afin de le révoquer ou le renouveler.

Le mainteneur examine les rapports en privé. Il peut demander un exemple minimal puis indiquer les versions concernées, le correctif et la conduite à tenir. Convenez d’une date de publication avec le mainteneur avant toute divulgation. Ne testez que des installations et données que vous êtes autorisé à utiliser.

## Versions et données

- Les correctifs du code source arrivent sur **main**. Consultez la dernière release source pour les binaires disponibles. Le canal signé **difew-overlay-updates** a son propre cycle de publication.
- Le serveur communautaire est un pilote local. Un serveur accessible à des tiers nécessite une revue de déploiement, TLS, une politique de conservation et un runtime Node corrigé. Les écritures sont destinées au client natif. Le partage d’une partie exige un aperçu suivi d’une action d’envoi.
- L’OCR utilise des DLL natives optionnelles pour les tests et les builds de développement. Le ZIP source autonome les exclut.
- La clé publique embarquée sert à vérifier les manifestes du canal historique. La clé privée reste hors dépôt et hors CI. Vérifiez le SHA-256 du paquet source téléchargé contre celui publié avec la release.

## English

Use GitHub’s private vulnerability reporting. Include the tested version, impact and a minimal redacted reproduction. Keep personal data, credentials and real game logs out of the report. The maintainer coordinates remediation and disclosure privately. Use public issues for ordinary bugs.
