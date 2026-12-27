# Pédalier DIY — firmware + plugin SimHub

Pédalier de simracing fait maison : accélérateur à capteur magnétique **AS5600**, frein à **load cell** lue par un **NAU7802** (24 bits), sur une **Arduino Pro Micro**. Windows le voit comme une manette « Pedalier DIY », sans pilote. Tous les réglages se font depuis **SimHub** et sont enregistrés dans le pédalier : il garde ses réglages SimHub fermé.

## Installation (utilisateur)

1. Téléchargez **`User.PedalierDIY.dll`** dans la [dernière release](https://github.com/XRockzen/SimHub-Pedalier/releases/latest).
2. Fermez SimHub et copiez la DLL dans le dossier de SimHub (souvent `C:\Program Files (x86)\SimHub`).
3. Lancez SimHub, acceptez d'activer le plugin, puis ouvrez **Pédalier DIY** dans le menu de gauche.
4. Branchez le pédalier : le voyant passe au vert. Relevez les positions dans **Calibration**, puis cliquez **Enregistrer** en haut à droite.

### Mises à jour

- **Plugin** : au démarrage de SimHub, un bandeau propose la nouvelle version. Cliquez **Installer**, puis redémarrez SimHub.
- **Pédalier** : quand un nouveau firmware est publié, le bandeau (ou la page **Pédalier › Mises à jour**) propose de l'installer. Le firmware est écrit par le câble USB en une vingtaine de secondes ; les réglages enregistrés sont conservés. Si ça échoue, relancez : le pédalier ne risque rien.

## Fonctions

| Onglet | Pages |
|---|---|
| Pédales | *En direct* : ce que reçoit le jeu. *Accélérateur*, *Frein* : courbe de réponse à la souris, zones mortes, filtrage. *Profils* : jeux de réglages sur le PC |
| Calibration | *Course* : 0 % et 100 % de chaque pédale. *Linéarisation* de l'accélérateur. *Zéro automatique* du frein |
| Pédalier | *Connexion*, *État* des capteurs, *Mises à jour* du plugin et du firmware |

Un réglage agit dès qu'on le change. **Enregistrer** le garde dans le pédalier, même débranché ; **Annuler** revient au dernier enregistrement.

Propriétés SimHub (dashboards, overlays) : `PedalierPlugin.Accelerateur`, `PedalierPlugin.Frein` (en %), `…Calibre`, `…Brut`, `PedalierPlugin.Connecte`, `PedalierPlugin.CapteursOK`.

## Matériel

| Élément | Référence | Bus | Achat |
|---|---|---|---|
| Microcontrôleur | Pro Micro 5 V / 16 MHz (ATmega32u4), USB-C | USB | [Amazon](https://www.amazon.fr/dp/B0D69JLJ97) |
| Accélérateur | Module AS5600 12 bits + aimant (lot de 4) | I2C 0x36 | [Amazon](https://www.amazon.fr/dp/B0D4YW7NVB) |
| ADC du frein | Module NAU7802 24 bits, Stemma QT / Qwiic (format Adafruit 4538 : VIN 3-5 V, régulateur intégré) | I2C 0x2A | [Amazon](https://www.amazon.fr/dp/B0FYLL3CC3) |
| Capteur du frein | Load cell Mavin NA151, alliage d'aluminium, 100 kg, 4 fils | via NAU7802 | [AliExpress](https://fr.aliexpress.com/item/1005004043359730.html) |

![Câblage](docs/cablage.png)

Détails : [cahier des charges](docs/CAHIER_DES_CHARGES.md) · [protocole série](docs/PROTOCOLE.md).

## Développement

```
firmware/Pedalier/        firmware définitif (Pedalier.ino)
firmware/Pedalier_Diag/   croquis de validation du matériel (statistiques de bruit)
firmware/carte/           carte Arduino « Pedalier DIY » (nom USB, PID 0x80F0)
firmware/build_firmware.ps1   compile le .hex sans l'IDE
plugin/                   plugin SimHub (C# 5, .NET Framework 4.8)
plugin/build.ps1          compile le plugin avec le MSBuild de Windows (-Deploy : copie dans SimHub)
plugin/tools/render_ui.ps1    rendu hors écran de chaque page (vérification sans SimHub)
plugin/tools/test_ui.ps1      teste que chaque contrôle change le bon réglage
plugin/tools/check_design.ps1 contrôle le respect du guide de design
release.ps1               publie une version (plugin + firmware) sur GitHub
```

- **Interface** : elle suit le [guide de design des plugins SimHub](https://github.com/XRockzen/SimHub-TeamPace/blob/main/docs/GUIDE-DESIGN.md). Couleurs et composants sont dans `Ui.cs` et `Styles.xaml`, nulle part ailleurs.
- **Carte Arduino** : copier `firmware/carte/pedalier` dans `Documents\Arduino\hardware\`, redémarrer l'IDE, choisir « Pedalier DIY (Pro Micro 5V) ». Bibliothèques : *Joystick* (MHeironimus) et *SparkFun Qwiic Scale NAU7802*.
- **Plugin** : aucun Visual Studio nécessaire, `plugin\build.ps1` utilise le MSBuild livré avec Windows.
- **Publier** : `.\release.ps1 -Version x.y.z -Notes "..."`. Penser à augmenter `FW_VERSION` dans `Pedalier.ino` quand le firmware change, et `CFG_VERSION` si le format des réglages change (le plugin sauvegarde et restaure alors les réglages pendant la mise à jour).

La mise à jour du firmware utilise [avrdude](https://github.com/avrdudes/avrdude) (GPL-2.0), joint tel quel à chaque release.
