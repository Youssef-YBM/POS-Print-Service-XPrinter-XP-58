# POS Print Service

Solution complète pour imprimer des tickets de caisse (reçus) sur une imprimante thermique ESC/POS (ex: XPrinter XP-58) directement depuis une application web, sans passer par le dialogue d'impression du navigateur.

Le projet est composé de deux briques indépendantes :

| Brique | Rôle | Stack |
|---|---|---|
| **`web/`** | Interface de caisse (saisie du ticket, configuration de l'imprimante) | Next.js 16, React 19, Tailwind CSS 4 |
| **`POSPrintService/`** | Service local Windows qui reçoit les requêtes HTTP et pilote l'imprimante physique | .NET (ASP.NET Core Minimal API), ESC/POS |

```
┌─────────────────────┐        HTTP (localhost:5000)        ┌──────────────────────┐        Spooler Windows        ┌─────────────────┐
│   Web App (Next.js)  │ ───────────────────────────────────▶│  POSPrintService      │ ──────────────────────────────▶│ Imprimante XP-58 │
│   bouton "Imprimer"  │ ◀───────────────────────────────────│  (Windows Service)    │                                │      (USB)       │
└─────────────────────┘              JSON                    └──────────────────────┘                                └─────────────────┘
```

Le service tourne en arrière-plan sur le poste caisse (Windows), démarre automatiquement avec la machine, et expose une API REST locale que le site web consomme pour déclencher les impressions.

---

## Sommaire

- [Pourquoi cette architecture](#pourquoi-cette-architecture)
- [Prérequis](#prérequis)
- [Installation rapide](#installation-rapide)
  - [1. Service d'impression (.NET)](#1-service-dimpression-net)
  - [2. Application web (Next.js)](#2-application-web-nextjs)
- [Configuration de l'imprimante](#configuration-de-limprimante)
- [API du service d'impression](#api-du-service-dimpression)
- [Déploiement en production](#déploiement-en-production)
  - [Installer comme service Windows](#installer-comme-service-windows)
- [Structure du projet](#structure-du-projet)
- [Dépannage](#dépannage)
- [Sécurité](#sécurité)
- [Licence](#licence)

---

## Pourquoi cette architecture

Un navigateur ne peut pas parler directement à une imprimante USB thermique : il n'a accès qu'au dialogue d'impression système, qui ne gère pas les commandes ESC/POS (coupe papier, alignement, formatage ligne par ligne, etc.). Ce projet contourne la limitation avec un petit service local (`POSPrintService`) qui :

- tourne sur le poste caisse, en tâche de fond, démarré automatiquement avec Windows ;
- expose une API HTTP sur `http://localhost:5000` ;
- reçoit les données du ticket en JSON, les convertit en commandes ESC/POS, et les envoie à l'imprimante via le **spooler d'impression Windows** (et non via une écriture de fichier, qui ne fonctionne pas de manière fiable pour les imprimantes USB partagées).

L'application web n'a donc besoin que d'un `fetch()` vers `localhost:5000` pour déclencher une impression.

---

## Prérequis

- **Windows 10/11** sur le poste caisse (le service utilise l'API du spooler Windows — `winspool.drv`)
- [.NET SDK 8.0+](https://dotnet.microsoft.com/download)
- [Node.js 20+](https://nodejs.org/)
- Une imprimante thermique ESC/POS (ex: XPrinter XP-58) installée dans **Windows → Imprimantes et scanners**, avec pilote fonctionnel
- Droits administrateur sur le poste caisse (pour installer le service Windows)

---

## Installation rapide

### 1. Service d'impression (.NET)

```bash
cd POSPrintService
dotnet restore
dotnet run
```

Le service démarre sur `http://0.0.0.0:5000`. Vérifie qu'il répond :

```powershell
Invoke-RestMethod http://localhost:5000/
```

```json
{ "status": "POSPrintService running", "version": "1.0.0", "os": "Microsoft Windows..." }
```

### 2. Application web (Next.js)

```bash
cd web
npm install
npm run dev
```

Ouvre [http://localhost:3000](http://localhost:3000). L'interface affiche un indicateur de connexion au service (`Prêt` / `Service hors ligne`) et un formulaire de ticket avec bouton **Imprimer le ticket**.

Si le site et le service tournent sur des machines différentes du même réseau, définis l'adresse du service dans `web/.env.local` :

```env
NEXT_PUBLIC_PRINT_SERVICE_URL=http://192.168.1.50:5000
```

---

## Configuration de l'imprimante

La configuration se fait depuis l'onglet **Configuration** de l'application web, ou directement via l'API :

```powershell
Invoke-RestMethod -Method POST -Uri http://localhost:5000/config `
  -ContentType "application/json" `
  -Body '{"Mode":"usb","PortName":"XP-58"}'
```

> **`PortName` doit être le nom EXACT de l'imprimante** tel qu'il apparaît dans *Windows → Imprimantes et scanners* (ex: `XP-58`), pas un nom de port générique comme `USB001`.

Modes disponibles :

| Mode | Description | Champs requis |
|---|---|---|
| `usb` | Imprimante USB installée sous Windows, via le spooler | `PortName` (nom de l'imprimante Windows) |
| `serial` | Imprimante connectée en port série | `PortName` (ex: `COM3`), `BaudRate` |
| `network` | Imprimante réseau (Ethernet/Wi-Fi, port RAW 9100) | `Host`, `Port` |
| `simulate` | Aucune impression réelle — génère un reçu HTML/JSON dans un dossier local (utile en dev) | `SimulateOutputDir` |

La configuration appliquée est sauvegardée dans `printer-config.json`, à côté de l'exécutable du service, et rechargée automatiquement à chaque démarrage. Les valeurs par défaut (au tout premier démarrage, avant toute configuration) viennent d'`appsettings.json` :

```json
{
  "Printer": {
    "Mode": "usb",
    "PortName": "XP-58",
    "BaudRate": 9600,
    "SimulateOutputDir": "./receipts",
    "AutoOpenBrowser": true
  }
}
```

---

## API du service d'impression

Base URL : `http://localhost:5000`

| Méthode | Route | Description |
|---|---|---|
| `GET` | `/` | Statut général du service (santé, version, OS) |
| `GET` | `/status` | État courant (idle / printing / error), mode actif, nombre de tickets imprimés |
| `GET` | `/config` | Configuration active de l'imprimante |
| `POST` | `/config` | Applique et sauvegarde une nouvelle configuration |
| `GET` | `/ports` | Liste des ports disponibles (COM, USB détectés, mode simulation) |
| `POST` | `/scan-ports` | Scanne les ports série à la recherche d'une imprimante ESC/POS |
| `POST` | `/test-connection?portName=COM3` | Teste la connexion sur un port série donné |
| `POST` | `/print` | Imprime un ticket (voir schéma ci-dessous) |
| `POST` | `/test-print` | Imprime un ticket de test préformaté |

### Exemple — `POST /print`

```json
{
  "receiptNo": "POS-000123",
  "cashier": "Youssef",
  "storeName": "Mon Commerce",
  "total": 67.00,
  "tax": 5.00,
  "discount": 0,
  "paymentMethod": "Espèces",
  "note": "Merci de votre visite",
  "items": [
    { "name": "Café", "qty": 2, "price": 25.00 },
    { "name": "Croissant", "qty": 1, "price": 17.00 }
  ]
}
```

Réponse :

```json
{ "success": true, "message": "Printed successfully" }
```

> Les noms de champs sont acceptés indifféremment en `camelCase` ou `PascalCase` (ASP.NET Core désérialise en mode insensible à la casse).

---

## Déploiement en production

### Installer comme service Windows

Le service utilise `UseWindowsService()` et peut être enregistré pour démarrer automatiquement avec Windows, avec redémarrage automatique en cas de plantage.

Un script d'installation est fourni : `POSPrintService/install-service.ps1`.

```powershell
# PowerShell, EN ADMINISTRATEUR, depuis le dossier POSPrintService
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass
.\install-service.ps1
```

Ce script :
1. publie l'application en exécutable autonome (`dotnet publish -r win-x64 --self-contained`) ;
2. installe le service Windows `POSPrintService` en démarrage **automatique** ;
3. configure un redémarrage automatique en cas de plantage ;
4. démarre le service.

Commandes utiles ensuite :

```powershell
Get-Service POSPrintService        # statut
Restart-Service POSPrintService    # après modification de appsettings.json
Stop-Service POSPrintService
```

Pour l'application web, build de production classique :

```bash
cd web
npm run build
npm run start
```

(ou déploiement sur Vercel / tout hébergeur Next.js — voir la note sur le contenu mixte HTTPS/HTTP ci-dessous).

---

## Structure du projet

```
.
├── POSPrintService/            # Service d'impression .NET
│   ├── Program.cs              # Définition des routes API
│   ├── PrinterService.cs       # Logique métier : ESC/POS, envoi vers l'imprimante
│   ├── RawPrinterHelper.cs     # Accès bas niveau au spooler Windows (winspool.drv)
│   ├── PrintWorker.cs          # Background service (logs de démarrage)
│   ├── Models.cs               # DTOs (PrintRequest, OrderItem, PrinterConfig)
│   ├── appsettings.json        # Config par défaut de l'imprimante
│   └── install-service.ps1     # Script d'installation comme service Windows
│
└── web/                        # Application Next.js
    ├── app/
    │   ├── page.tsx             # Interface de caisse (ticket + configuration)
    │   └── layout.tsx
    ├── lib/
    │   └── printService.ts      # Client HTTP vers POSPrintService
    └── ...
```

---

## Dépannage

| Symptôme | Cause probable | Solution |
|---|---|---|
| `Service hors ligne` dans le site web | Le service .NET n'est pas lancé, ou mauvais port/hôte | Vérifie `dotnet run` / `Get-Service POSPrintService`, ou `NEXT_PUBLIC_PRINT_SERVICE_URL` |
| `success: true` mais rien ne s'imprime | `PortName` = nom de port générique (`USB001`) au lieu du nom réel de l'imprimante Windows | Utilise le nom exact affiché dans *Imprimantes et scanners* |
| `OpenPrinter a échoué` dans les logs | Nom d'imprimante incorrect, ou le compte du service n'a pas les droits | Vérifie le nom exact ; si le service tourne en `LocalSystem`, essaie de le faire tourner sous ton compte utilisateur (`services.msc` → Connexion) |
| Ticket bloqué dans la file d'attente Windows | Pilote de l'imprimante mal configuré | Ouvre la file d'attente de l'imprimante dans Windows, active *Imprimer directement sur l'imprimante* dans les propriétés avancées |
| Requête bloquée par le navigateur en production | Site en `https://` appelant un service en `http://localhost` (contenu mixte) | Sers le site en local en `http://`, ou place un reverse proxy HTTPS devant le service |
| Config perdue après redémarrage du PC | `printer-config.json` généré dans un dossier différent de celui où tourne le service publié | Vérifie que `appsettings.json` contient déjà les bonnes valeurs par défaut, et que le service est bien installé au même endroit à chaque publication |

---

## Sécurité

- Le service n'expose **aucune authentification** sur son API — il est prévu pour tourner en `localhost` sur un poste de caisse physique, pas pour être exposé sur Internet.
- `AllowAnyOrigin()` est activé côté CORS pour simplifier l'intégration locale. Si le service doit être accessible depuis plusieurs machines du réseau, envisage de restreindre les origines et d'ajouter une authentification simple (clé API, réseau isolé, etc.) avant toute exposition plus large.
- N'expose jamais ce service directement sur Internet sans reverse proxy authentifié.

---

## Licence

À définir selon le contexte du projet (privé / MIT / etc.).