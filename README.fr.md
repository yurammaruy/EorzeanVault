<p align="center"><img src="images/banner.png" alt="Eorzean Vault" width="100%"></p>

# Eorzean Vault

[Português](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [Deutsch](README.de.md) · **Français**

Tous vos stockages FFXIV dans un seul coffre.

## Fonctionnalités

- Un panneau par stockage, avec son icône, tous visibles en même temps
- **Glissez** un objet d'un panneau à l'autre pour le transférer
- Onglet principal pour ce qui s'ouvre partout ; servants et réserve dans un second onglet
- Ouvre la sacoche, masquée, avec le coffre (désactivable)
- Recherche, filtres par catégorie et stockage, tri
- Indique où se trouve chaque objet et combien vous en avez
- Onglet **Ranger** : les piles à fusionner pour libérer des emplacements
- Interface en portugais (par défaut), anglais, japonais, allemand et français

> Eorzean Vault **n'augmente pas** la limite de stockage du jeu. Il relie vos inventaires : tout voir ensemble et déplacer les objets.

## Stockages pris en charge

| Stockage | Quand il est lu |
|---|---|
| Inventaire | Automatiquement |
| Arsenal | Automatiquement |
| Sacoche de chocobo | À l'ouverture de la sacoche |
| Sacoche premium | Avec l'abonnement, à l'ouverture |
| Inventaire du servant | À l'ouverture de l'inventaire de chaque servant |
| Réserve du logement | À l'ouverture de la réserve chez vous |

Les données lues sont enregistrées sur votre ordinateur et restent visibles après fermeture.

## Déplacer des objets

Cliquez sur un objet, choisissez la pile et la destination. Chaque clic déplace **une pile** ; ni file d'attente ni automatisation.

| De | Vers |
|---|---|
| Inventaire | Arsenal (équipement), sacoches, servant ouvert, réserve (meubles) |
| Arsenal | Inventaire, sacoches, servant ouvert |
| Sacoches | Inventaire, Arsenal |
| Servant | Inventaire (l'équipement peut aller à l'Arsenal) |
| Réserve | Inventaire |

La sacoche, le servant ou la réserve doivent être ouverts en jeu. La réserve n'accepte que les meubles, est **expérimentale** et désactivée au départ.

## Installation

1. En jeu, tapez `/xlsettings` et ouvrez l'onglet **Experimental**
2. Dans **Custom Plugin Repositories**, collez l'adresse ci-dessous, cliquez sur **+** et enregistrez
3. Tapez `/xlplugins`, cherchez **Eorzean Vault** et installez-le

```
https://raw.githubusercontent.com/yurammaruy/EorzeanVault/main/repo.json
```

## Utilisation

`/evault` ouvre le coffre. `/evault potion` lance une recherche. La langue se change dans les paramètres.

## Avertissement

Les plugins tiers ne sont pas autorisés par les conditions d'utilisation de Square Enix. À vos risques. FINAL FANTASY XIV © SQUARE ENIX. Projet de fan, sans lien avec Square Enix.

## Marques et actions groupées

- **Clic droit** sur un objet : menu du jeu avec en plus *vendre*, *vendre contre sceaux*, *déchet*, *extraire la matéria*.
- **Vendre / Sceaux :** chez un PNJ ou à la Livraison experte, une fenêtre liste les objets marqués ; après confirmation, la vente se fait un par un.
- **Supprimer les déchets** et **Extraire la matéria :** boutons en bas, toujours avec liste de confirmation. Les objets de panoplie ou sertis de matéria ne sont jamais jetés.
- Filtre **Afficher** : extractibles, prêts (100 %) ou marqués.
- Tout passe par les fenêtres du jeu, un objet à la fois, avec bouton d'arrêt. Automatiser peut enfreindre les CGU ; à vos risques.
