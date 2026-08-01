'use client';

import { useState, useEffect, useCallback } from 'react';
import {
  checkServiceOnline,
  getServiceStatus,
  printReceipt,
  sendTestPrint,
  getAvailablePorts,
  savePrinterConfig,
  type ServiceStatus,
  type PrintReceiptPayload,
} from '@/lib/printService';
import { Toaster, toast } from 'sonner';
import {
  Printer,
  CheckCircle2,
  XCircle,
  RefreshCw,
  Play,
  Save,
  FlaskConical,
  Usb,
  Wifi,
  Loader2,
  ShoppingBag,
  Plus,
  Trash2,
  FileText,
  HelpCircle,
} from 'lucide-react';

export default function HomePage() {
  const [online, setOnline] = useState<boolean | null>(null);
  const [status, setStatus] = useState<ServiceStatus | null>(null);
  const [checking, setChecking] = useState(false);

  // Tab state
  const [activeTab, setActiveTab] = useState<'pos' | 'config'>('pos');

  // Receipt form / demo order
  const [storeName, setStoreName] = useState('Mon Commerce POS');
  const [cashier, setCashier] = useState('Youssef');
  const [paymentMethod, setPaymentMethod] = useState('Espèces');
  const [note, setNote] = useState('Merci de votre visite !');
  const [items, setItems] = useState([
    { name: 'Café Espresso', qty: 2, price: 15 },
    { name: 'Croissant au beurre', qty: 1, price: 12 },
    { name: 'Jus d\'orange frais', qty: 1, price: 25 },
  ]);

  const [printing, setPrinting] = useState(false);

  // Config state
  const [mode, setMode] = useState<'simulate' | 'usb' | 'serial' | 'network'>('simulate');
  const [ports, setPorts] = useState<{ name: string; type: string; label: string }[]>([]);
  const [selectedPort, setSelectedPort] = useState('');
  const [networkHost, setNetworkHost] = useState('192.168.1.100');
  const [networkPort, setNetworkPort] = useState('9100');
  const [saving, setSaving] = useState(false);
  const [loadingPorts, setLoadingPorts] = useState(false);

  const checkStatus = useCallback(async () => {
    setChecking(true);
    const isOnline = await checkServiceOnline();
    setOnline(isOnline);
    if (isOnline) {
      const s = await getServiceStatus();
      setStatus(s);
      if (s?.mode) setMode(s.mode as any);
    } else {
      setStatus(null);
    }
    setChecking(false);
  }, []);

  const loadPorts = useCallback(async () => {
    if (!online) return;
    setLoadingPorts(true);
    try {
      const p = await getAvailablePorts();
      setPorts(p);
      if (p.length > 0 && !selectedPort) setSelectedPort(p[0].name);
    } catch {
      toast.error('Erreur lors de la détection des ports');
    } finally {
      setLoadingPorts(false);
    }
  }, [online, selectedPort]);

  useEffect(() => {
    void checkStatus();
  }, [checkStatus]);

  useEffect(() => {
    if (online) void loadPorts();
  }, [online, loadPorts]);

  const total = items.reduce((sum, item) => sum + item.qty * item.price, 0);

  const handleAddItem = () => {
    setItems([...items, { name: 'Nouvel article', qty: 1, price: 10 }]);
  };

  const handleRemoveItem = (index: number) => {
    setItems(items.filter((_, i) => i !== index));
  };

  const handlePrintReceipt = async () => {
    if (!online) {
      toast.error('Service POSPrintService hors ligne ! Lancez l\'application .NET d\'abord.');
      return;
    }
    setPrinting(true);
    const payload: PrintReceiptPayload = {
      receiptNo: Math.floor(1000 + Math.random() * 9000).toString(),
      cashier,
      storeName,
      total,
      paymentMethod,
      note,
      items,
    };

    try {
      await printReceipt(payload);
      toast.success(
        status?.mode === 'simulate'
          ? '📄 Reçu simulé généré ! (Vérifiez le dossier receipts/ ou votre navigateur)'
          : '🖨️ Reçu envoyé à l\'imprimante !'
      );
      void checkStatus();
    } catch (err: any) {
      toast.error(err.message || 'Échec de l\'impression');
    } finally {
      setPrinting(false);
    }
  };

  const handleSaveConfig = async () => {
    if (!online) return;
    setSaving(true);
    try {
      const cfg =
        mode === 'simulate'
          ? { mode, autoOpenBrowser: true, simulateOutputDir: './receipts' }
          : mode === 'network'
          ? { mode, portName: `${networkHost}:${networkPort}`, host: networkHost, port: parseInt(networkPort) }
          : { mode, portName: selectedPort };

      await savePrinterConfig(cfg);
      toast.success('Configuration imprimante enregistrée !');
      void checkStatus();
    } catch (err: any) {
      toast.error(err.message || 'Échec de l\'enregistrement');
    } finally {
      setSaving(false);
    }
  };

  return (
    <main className="min-h-screen bg-slate-900 text-slate-100 flex flex-col font-sans">
      <Toaster position="top-right" richColors />

      {/* Header */}
      <header className="border-b border-slate-800 bg-slate-950/60 backdrop-blur-md px-6 py-4 flex items-center justify-between">
        <div className="flex items-center gap-3">
          <div className="p-2.5 bg-indigo-600/20 border border-indigo-500/30 rounded-xl text-indigo-400">
            <Printer className="h-6 w-6" />
          </div>
          <div>
            <h1 className="text-xl font-bold tracking-tight text-white">POS Print Service Demo</h1>
            <p className="text-xs text-slate-400">Test d&apos;impression ticket caisse via POSPrintService local</p>
          </div>
        </div>

        {/* Status Badge */}
        <div className="flex items-center gap-3">
          <div
            className={`px-3 py-1.5 rounded-full text-xs font-semibold flex items-center gap-2 border ${
              online === null
                ? 'bg-slate-800 text-slate-400 border-slate-700'
                : online
                ? 'bg-emerald-500/10 text-emerald-400 border-emerald-500/30'
                : 'bg-rose-500/10 text-rose-400 border-rose-500/30'
            }`}
          >
            {checking ? (
              <Loader2 className="h-3.5 w-3.5 animate-spin" />
            ) : online ? (
              <CheckCircle2 className="h-3.5 w-3.5" />
            ) : (
              <XCircle className="h-3.5 w-3.5" />
            )}
            <span>
              {online === null ? 'Vérification...' : online ? 'Service Connecté (localhost:5000)' : 'Service Hors Ligne'}
            </span>
          </div>

          <button
            onClick={checkStatus}
            disabled={checking}
            className="p-2 rounded-lg bg-slate-800 hover:bg-slate-700 text-slate-300 transition-colors border border-slate-700"
            title="Actualiser le statut"
          >
            <RefreshCw className={`h-4 w-4 ${checking ? 'animate-spin' : ''}`} />
          </button>
        </div>
      </header>

      {/* Main Container */}
      <div className="flex-1 max-w-6xl w-full mx-auto p-6 space-y-6">

        {/* Navigation Tabs */}
        <div className="flex border-b border-slate-800 gap-4">
          <button
            onClick={() => setActiveTab('pos')}
            className={`pb-3 text-sm font-semibold flex items-center gap-2 border-b-2 transition-all ${
              activeTab === 'pos'
                ? 'border-indigo-500 text-indigo-400'
                : 'border-transparent text-slate-400 hover:text-slate-200'
            }`}
          >
            <ShoppingBag className="h-4 w-4" /> Caisse & Reçu
          </button>
          <button
            onClick={() => setActiveTab('config')}
            className={`pb-3 text-sm font-semibold flex items-center gap-2 border-b-2 transition-all ${
              activeTab === 'config'
                ? 'border-indigo-500 text-indigo-400'
                : 'border-transparent text-slate-400 hover:text-slate-200'
            }`}
          >
            <Printer className="h-4 w-4" /> Configuration Imprimante
            {status?.mode && (
              <span className="px-2 py-0.5 text-[10px] uppercase font-mono rounded bg-slate-800 text-indigo-300 border border-slate-700">
                {status.mode}
              </span>
            )}
          </button>
        </div>

        {/* TAB 1: POS / PRINT RECEIPT */}
        {activeTab === 'pos' && (
          <div className="grid md:grid-cols-12 gap-6">

            {/* Form Column */}
            <div className="md:col-span-7 bg-slate-800/50 border border-slate-700/60 rounded-2xl p-6 space-y-6">
              <h2 className="text-lg font-bold text-white flex items-center gap-2">
                <ShoppingBag className="h-5 w-5 text-indigo-400" /> Informations de la Commande
              </h2>

              <div className="grid grid-cols-2 gap-4">
                <div>
                  <label className="text-xs text-slate-400 mb-1 block">Nom du magasin</label>
                  <input
                    type="text"
                    value={storeName}
                    onChange={(e) => setStoreName(e.target.value)}
                    className="w-full bg-slate-900 border border-slate-700 rounded-lg px-3 py-2 text-sm text-white focus:outline-none focus:border-indigo-500"
                  />
                </div>
                <div>
                  <label className="text-xs text-slate-400 mb-1 block">Nom du caissier</label>
                  <input
                    type="text"
                    value={cashier}
                    onChange={(e) => setCashier(e.target.value)}
                    className="w-full bg-slate-900 border border-slate-700 rounded-lg px-3 py-2 text-sm text-white focus:outline-none focus:border-indigo-500"
                  />
                </div>
              </div>

              {/* Items List */}
              <div className="space-y-3">
                <div className="flex items-center justify-between">
                  <label className="text-xs font-semibold text-slate-400 uppercase tracking-wider">Articles</label>
                  <button
                    onClick={handleAddItem}
                    className="text-xs text-indigo-400 hover:text-indigo-300 flex items-center gap-1"
                  >
                    <Plus className="h-3.5 w-3.5" /> Ajouter un article
                  </button>
                </div>

                {items.map((item, idx) => (
                  <div key={idx} className="flex items-center gap-2 bg-slate-900/60 p-2.5 rounded-lg border border-slate-800">
                    <input
                      type="text"
                      value={item.name}
                      onChange={(e) => {
                        const newItems = [...items];
                        newItems[idx].name = e.target.value;
                        setItems(newItems);
                      }}
                      className="flex-1 bg-transparent text-sm text-white focus:outline-none"
                      placeholder="Article"
                    />
                    <input
                      type="number"
                      value={item.qty}
                      onChange={(e) => {
                        const newItems = [...items];
                        newItems[idx].qty = parseInt(e.target.value) || 1;
                        setItems(newItems);
                      }}
                      className="w-14 bg-slate-800 border border-slate-700 rounded text-center text-sm text-white py-1"
                    />
                    <span className="text-xs text-slate-500">x</span>
                    <input
                      type="number"
                      value={item.price}
                      onChange={(e) => {
                        const newItems = [...items];
                        newItems[idx].price = parseFloat(e.target.value) || 0;
                        setItems(newItems);
                      }}
                      className="w-20 bg-slate-800 border border-slate-700 rounded text-right text-sm text-white py-1 px-2"
                    />
                    <span className="text-xs text-slate-400">DH</span>
                    <button
                      onClick={() => handleRemoveItem(idx)}
                      className="text-slate-500 hover:text-rose-400 p-1"
                    >
                      <Trash2 className="h-4 w-4" />
                    </button>
                  </div>
                ))}
              </div>

              <div className="grid grid-cols-2 gap-4 pt-2">
                <div>
                  <label className="text-xs text-slate-400 mb-1 block">Mode de Paiement</label>
                  <select
                    value={paymentMethod}
                    onChange={(e) => setPaymentMethod(e.target.value)}
                    className="w-full bg-slate-900 border border-slate-700 rounded-lg px-3 py-2 text-sm text-white"
                  >
                    <option>Espèces</option>
                    <option>Carte Bancaire</option>
                    <option>Chèque</option>
                  </select>
                </div>
                <div>
                  <label className="text-xs text-slate-400 mb-1 block">Note bas de reçu</label>
                  <input
                    type="text"
                    value={note}
                    onChange={(e) => setNote(e.target.value)}
                    className="w-full bg-slate-900 border border-slate-700 rounded-lg px-3 py-2 text-sm text-white"
                  />
                </div>
              </div>

              {/* Action Button */}
              <button
                onClick={handlePrintReceipt}
                disabled={printing || !online}
                className="w-full py-3.5 px-4 bg-indigo-600 hover:bg-indigo-500 disabled:bg-slate-800 disabled:text-slate-500 text-white font-bold rounded-xl transition-all shadow-lg shadow-indigo-600/20 flex items-center justify-center gap-2 text-sm"
              >
                {printing ? (
                  <Loader2 className="h-5 w-5 animate-spin" />
                ) : (
                  <Printer className="h-5 w-5" />
                )}
                <span>Imprimer le ticket ({total.toFixed(2)} DH)</span>
              </button>
            </div>

            {/* Ticket Preview Column */}
            <div className="md:col-span-5 flex flex-col items-center">
              <div className="w-full max-w-sm bg-amber-50 text-slate-900 p-6 rounded-t-2xl shadow-2xl font-mono text-xs space-y-4 border-t-8 border-indigo-500 relative">
                <div className="text-center space-y-1">
                  <p className="font-bold text-base tracking-tight">{storeName}</p>
                  <p className="text-[10px] text-slate-500">TICKET DE CAISSE SIMULÉ</p>
                  <div className="border-b border-dashed border-slate-300 my-2" />
                </div>

                <div className="flex justify-between text-[11px] text-slate-600">
                  <span>Caissier: {cashier}</span>
                  <span>{paymentMethod}</span>
                </div>

                <div className="border-b border-slate-200 pb-2">
                  <div className="flex justify-between font-bold text-[11px] mb-1">
                    <span>ARTICLE</span>
                    <span>QTE x PRIX</span>
                  </div>
                  {items.map((it, i) => (
                    <div key={i} className="flex justify-between text-[11px] py-0.5">
                      <span className="truncate max-w-[140px]">{it.name}</span>
                      <span>
                        {it.qty} x {it.price.toFixed(2)} = {(it.qty * it.price).toFixed(2)}
                      </span>
                    </div>
                  ))}
                </div>

                <div className="space-y-1 pt-1">
                  <div className="flex justify-between font-bold text-sm">
                    <span>TOTAL</span>
                    <span>{total.toFixed(2)} MAD</span>
                  </div>
                </div>

                {note && <p className="text-center text-[10px] italic text-slate-500 pt-2">{note}</p>}

                {/* Simulated Tear Effect */}
                <div className="absolute -bottom-3 left-0 right-0 h-3 bg-slate-900 clip-zigzag" />
              </div>
            </div>

          </div>
        )}

        {/* TAB 2: CONFIGURATION */}
        {activeTab === 'config' && (
          <div className="max-w-2xl mx-auto space-y-6">
            <div className="bg-slate-800/50 border border-slate-700/60 rounded-2xl p-6 space-y-6">
              <div>
                <h2 className="text-lg font-bold text-white">Mode de fonctionnement</h2>
                <p className="text-xs text-slate-400">Sélectionnez le mode de votre imprimante thermique POSPrintService</p>
              </div>

              <div className="grid grid-cols-2 gap-3">
                <button
                  onClick={() => setMode('simulate')}
                  className={`p-4 rounded-xl border text-left flex flex-col gap-2 transition-all ${
                    mode === 'simulate'
                      ? 'border-indigo-500 bg-indigo-500/10 text-indigo-300'
                      : 'border-slate-800 bg-slate-900/40 text-slate-400 hover:border-slate-700'
                  }`}
                >
                  <FlaskConical className="h-5 w-5" />
                  <span className="font-bold text-sm text-white">Simulation</span>
                  <span className="text-[11px] text-slate-400">Génère un fichier HTML dans ./receipts sans imprimante</span>
                </button>

                <button
                  onClick={() => setMode('usb')}
                  className={`p-4 rounded-xl border text-left flex flex-col gap-2 transition-all ${
                    mode === 'usb'
                      ? 'border-indigo-500 bg-indigo-500/10 text-indigo-300'
                      : 'border-slate-800 bg-slate-900/40 text-slate-400 hover:border-slate-700'
                  }`}
                >
                  <Usb className="h-5 w-5" />
                  <span className="font-bold text-sm text-white">USB Direct</span>
                  <span className="text-[11px] text-slate-400">Imprimante XP-58IIH branchée en USB</span>
                </button>
              </div>

              {mode === 'usb' && (
                <div className="space-y-3 pt-2">
                  <label className="text-xs text-slate-400 block">Port USB / Port Com Détecté</label>
                  {loadingPorts ? (
                    <div className="text-xs text-slate-400 flex items-center gap-2">
                      <Loader2 className="h-4 w-4 animate-spin" /> Recherche des ports...
                    </div>
                  ) : ports.length === 0 ? (
                    <p className="text-xs text-amber-400">Aucun port USB physique détecté. (Utilisez Simulation pour tester)</p>
                  ) : (
                    <select
                      value={selectedPort}
                      onChange={(e) => setSelectedPort(e.target.value)}
                      className="w-full bg-slate-900 border border-slate-700 rounded-lg px-3 py-2 text-sm text-white"
                    >
                      {ports.map((p) => (
                        <option key={p.name} value={p.name}>
                          {p.label} ({p.name})
                        </option>
                      ))}
                    </select>
                  )}
                </div>
              )}

              <button
                onClick={handleSaveConfig}
                disabled={saving || !online}
                className="w-full py-3 bg-indigo-600 hover:bg-indigo-500 disabled:bg-slate-800 text-white font-bold rounded-xl text-sm transition-all flex items-center justify-center gap-2"
              >
                {saving ? <Loader2 className="h-4 w-4 animate-spin" /> : <Save className="h-4 w-4" />}
                <span>Enregistrer la Configuration</span>
              </button>
            </div>

            {/* Help / Guide Box */}
            <div className="bg-slate-800/30 border border-slate-800 rounded-2xl p-6 space-y-3 text-xs text-slate-400">
              <h3 className="font-bold text-sm text-slate-200 flex items-center gap-2">
                <HelpCircle className="h-4 w-4 text-indigo-400" /> Guide de démarrage rapide POSPrintService (.NET 8)
              </h3>
              <ol className="list-decimal list-inside space-y-1.5 text-slate-300">
                <li>Ouvrez le projet <code className="text-indigo-300">POSPrintService</code> dans Visual Studio 2022 ou VS Code.</li>
                <li>Exécutez <code className="text-indigo-300">dotnet run</code> ou double-cliquez sur le fichier <code className="text-indigo-300">.exe</code> généré.</li>
                <li>Le service écoute sur <code className="text-indigo-300">http://localhost:5000</code>.</li>
                <li>Cliquez sur le bouton <strong>Imprimer le ticket</strong> ci-dessus !</li>
              </ol>
            </div>
          </div>
        )}

      </div>
    </main>
  );
}
