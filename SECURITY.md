# Sécurité / Security

Signalez une faille en privé via l’onglet **Security → Report a vulnerability** du dépôt source. La déclaration privée doit être activée par le mainteneur à l’ouverture du dépôt. Pour un bogue ordinaire, utilisez les tickets publics et des données fictives. Ne joignez ni jetons, ni replays réels, ni journaux complets.

Please include the tested version, impact, and a redacted description. The maintainer reviews reports privately and coordinates a fix and announcement. The latest published source edition receives fixes. The existing signed distribution is maintained through its own release channel.

Les données rejouées peuvent contenir des pseudonymes et sont sensibles. L’édition source garde ses fichiers séparés. Le client communautaire utilise un jeton généré par le serveur. Le service pilote écoute sur l’interface de bouclage par défaut. Une instance partagée nécessite une revue de déploiement, TLS, des sauvegardes et une politique de conservation.

La clé publique embarquée sert à vérifier les signatures du canal historique. La clé privée de signature reste hors dépôt et hors CI. En cas d’exposition confirmée, révoquez les accès concernés et annoncez la procédure de remplacement par un canal de confiance.
