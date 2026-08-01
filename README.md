# POSPrintDemo

Projet autonome combinant :
1. **Next.js Web POS UI** (`/web`) : Interface moderne avec simulation de caisse, personnalisation de reçus et onglet de configuration d'imprimante.
2. **POSPrintService** (`/POSPrintService`) : Service d'impression d'arrière-plan en .NET 8 (Worker Service / Minimal API) compatible Windows / Linux / macOS.

---

## Structure du Répertoire

```
POSPrintDemo/
├── web/                       ← Application Next.js (Interface caisse + Config)
│   ├── app/page.tsx           ← Interface interactive de caisse & configuration
│   └── lib/printService.ts    ← Client HTTP pour contacter localhost:5000
│
├── POSPrintService/           ← Service Backend .NET 8
│   ├── Program.cs             ← Minimal API HTTP (localhost:5000)
│   ├── PrinterService.cs      ← Logique ESC/POS + Mode simulation (HTML/JSON)
│   ├── PrintWorker.cs         ← Service d'arrière-plan
│   └── appsettings.json       ← Configuration par défaut
```

---

## 🚀 Démarrage Rapide

### 1. Lancer l'application Web (Next.js)

```bash
cd web
npm run dev
```

L'application web sera accessible sur **http://localhost:3000**.

---

### 2. Lancer le service d'impression (POSPrintService - .NET 8)

Assurez-vous d'avoir le [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) installé.

```bash
cd POSPrintService
dotnet run
```

Le service écoutera sur **http://localhost:5000**.

---

## 🧪 Mode Simulation

Par défaut, le service est configuré en mode `"simulate"`.

1. Cliquez sur **Imprimer le ticket** dans l'application Web.
2. La requête HTTP `POST http://localhost:5000/print` est envoyée au service local.
3. Le service génère automatiquement :
   - Un fichier **HTML** visuel du ticket sous `./POSPrintService/receipts/`
   - Un fichier **JSON** contenant les données brutes sous `./POSPrintService/receipts/`
4. Le ticket HTML s'ouvre automatiquement dans votre navigateur par défaut ! 🌐

---

## 🖨️ Passer à l'imprimante USB physique (ex. XP-58IIH)

1. Branchez votre imprimante en USB.
2. Accédez à l'onglet **Configuration Imprimante** dans l'application Web (http://localhost:3000).
3. Basculez le mode sur **USB Direct**.
4. Sélectionnez le port détecté (ex. `USB001` sous Windows ou `/dev/usb/lp0` sous Linux).
5. Cliquez sur **Enregistrer la Configuration**.
