"use client";

import { useState, useEffect } from "react";
import { Printer, RefreshCw, Settings, Receipt, CreditCard, User, Store, DollarSign, Percent, FileText, CheckCircle, Loader2, Search, AlertCircle } from "lucide-react";
import { Toaster, toast } from "sonner";
import * as printService from "@/lib/printService";

type OrderItem = {
  id: string;
  name: string;
  qty: number;
  price: number;
};

type PrinterConfig = {
  mode: string;
  portName?: string;
  host?: string;
  port?: number;
  baudRate?: number;
  simulateOutputDir?: string;
  autoOpenBrowser?: boolean;
};

type PortInfo = {
  name: string;
  type: string;
  label: string;
};

export default function HomePage() {
  const [items, setItems] = useState<OrderItem[]>([
    { id: "1", name: "Café", qty: 2, price: 25.00 },
    { id: "2", name: "Croissant", qty: 1, price: 15.00 },
    { id: "3", name: "Jus d'orange", qty: 1, price: 20.00 },
  ]);
  const [storeName, setStoreName] = useState("Mon Magasin");
  const [cashier, setCashier] = useState("John Doe");
  const [paymentMethod, setPaymentMethod] = useState("Espèces");
  const [note, setNote] = useState("");
  const [tax, setTax] = useState(0);
  const [discount, setDiscount] = useState(0);
  
  const [loading, setLoading] = useState(false);
  const [status, setStatus] = useState<printService.ServiceStatus | null>(null);
  const [config, setConfig] = useState<PrinterConfig>({
    mode: "simulate",
    simulateOutputDir: "./receipts",
    autoOpenBrowser: true,
  });
  const [ports, setPorts] = useState<PortInfo[]>([]);
  const [activeTab, setActiveTab] = useState<"receipt" | "config">("receipt");
  const [serviceOnline, setServiceOnline] = useState(false);
  const [scanning, setScanning] = useState(false);
  const [detectionStatus, setDetectionStatus] = useState<string>("");

  useEffect(() => {
    checkService();
    fetchStatus();
    fetchPorts();
    loadConfig();
  }, []);

  const checkService = async () => {
    try {
      const online = await printService.checkServiceOnline();
      setServiceOnline(online);
      if (!online) {
        toast.error("Service d'impression non disponible sur http://localhost:5000");
      }
    } catch (error) {
      setServiceOnline(false);
      toast.error("Service d'impression non disponible");
    }
  };

  const fetchStatus = async () => {
    try {
      const data = await printService.getServiceStatus();
      setStatus(data);
    } catch (error) {
      console.error("Erreur status:", error);
    }
  };

  const fetchPorts = async () => {
    try {
      const data = await printService.getAvailablePorts();
      // S'assurer que les données sont valides
      if (Array.isArray(data)) {
        const validPorts = data.filter(p => p && typeof p === 'object' && p.name);
        setPorts(validPorts);
      } else {
        setPorts([]);
      }
    } catch (error) {
      console.error("Erreur ports:", error);
      setPorts([]);
    }
  };

  const detectPrinter = async () => {
    setScanning(true);
    setDetectionStatus("🔍 Recherche de l'imprimante en cours...");
    toast.info("🔍 Recherche de l'imprimante...");
    
    try {
      // 1. Récupérer les ports disponibles
      const detectedPorts = await printService.getAvailablePorts();
      console.log("Ports détectés (bruts):", detectedPorts);
      
      // Valider et nettoyer les données
      let validPorts: PortInfo[] = [];
      if (Array.isArray(detectedPorts)) {
        validPorts = detectedPorts
          .filter(p => p && typeof p === 'object' && p.name)
          .map(p => ({
            name: String(p.name || ''),
            type: String(p.type || 'unknown'),
            label: String(p.label || p.name || '')
          }));
      }
      
      console.log("Ports valides:", validPorts);
      
      if (!validPorts || validPorts.length === 0) {
        setDetectionStatus("❌ Aucun port détecté. Vérifiez la connexion USB.");
        toast.warning("⚠️ Aucun port détecté. Vérifiez que l'imprimante est connectée.");
        setPorts([]);
        setScanning(false);
        return;
      }

      // 2. Filtrer les ports qui pourraient être une imprimante
      const printerKeywords = ['usb', 'com', 'lp', 'tty', 'cu', 'serial'];
      const printerPorts = validPorts.filter(p => {
        const nameLower = (p.name || '').toLowerCase();
        const labelLower = (p.label || '').toLowerCase();
        return printerKeywords.some(keyword => 
          nameLower.includes(keyword) || labelLower.includes(keyword)
        );
      });

      console.log("Ports imprimante potentiels:", printerPorts);

      if (printerPorts.length > 0) {
        // Prendre le premier port trouvé
        const firstPort = printerPorts[0];
        const mode = firstPort.type === 'serial' || firstPort.name.toLowerCase().includes('com') 
          ? 'serial' 
          : 'usb';
        
        setConfig({
          ...config,
          mode: mode,
          portName: firstPort.name,
        });
        setDetectionStatus(`✅ Imprimante détectée sur ${firstPort.label || firstPort.name}`);
        toast.success(`✅ Imprimante détectée sur ${firstPort.label || firstPort.name}`);
        
        // Sauvegarder automatiquement la configuration
        await printService.savePrinterConfig({
          mode: mode,
          portName: firstPort.name,
          baudRate: config.baudRate || 9600,
        });
        toast.success("✅ Configuration sauvegardée automatiquement");
      } else {
        // Si aucun port imprimante n'est trouvé, proposer tous les ports
        setDetectionStatus(`ℹ️ ${validPorts.length} port(s) détecté(s). Sélectionnez-en un manuellement.`);
        toast.info(`ℹ️ ${validPorts.length} port(s) disponible(s). Choisissez dans la liste.`);
        
        // Mettre à jour la liste des ports
        setPorts(validPorts);
      }
    } catch (error: any) {
      console.error("Erreur détection:", error);
      setDetectionStatus(`❌ Erreur: ${error?.message || "Vérifiez que le service est en cours d'exécution"}`);
      toast.error(`❌ Erreur de détection: ${error?.message || "Service indisponible"}`);
    } finally {
      setScanning(false);
    }
  };

  const loadConfig = async () => {
    try {
      const response = await fetch("http://localhost:5000/config");
      if (response.ok) {
        const data = await response.json();
        setConfig({
          mode: data.mode || "simulate",
          portName: data.portName,
          host: data.host,
          port: data.port,
          baudRate: data.baudRate,
          simulateOutputDir: data.simulateOutputDir || "./receipts",
          autoOpenBrowser: data.autoOpenBrowser !== undefined ? data.autoOpenBrowser : true,
        });
      }
    } catch (error) {
      console.error("Erreur chargement config:", error);
    }
  };

  const handleAddItem = () => {
    const newItem: OrderItem = {
      id: Date.now().toString(),
      name: "Nouvel article",
      qty: 1,
      price: 0,
    };
    setItems([...items, newItem]);
  };

  const handleRemoveItem = (id: string) => {
    setItems(items.filter(item => item.id !== id));
  };

  const handleItemChange = (id: string, field: keyof OrderItem, value: string | number) => {
    setItems(items.map(item => 
      item.id === id ? { ...item, [field]: value } : item
    ));
  };

  const calculateSubtotal = () => {
    return items.reduce((sum, item) => sum + item.qty * item.price, 0);
  };

  const calculateTax = () => {
    return (calculateSubtotal() * tax) / 100;
  };

  const calculateDiscount = () => {
    return (calculateSubtotal() * discount) / 100;
  };

  const calculateTotal = () => {
    return calculateSubtotal() + calculateTax() - calculateDiscount();
  };

  const handlePrint = async () => {
    if (items.length === 0) {
      toast.error("Ajoutez au moins un article");
      return;
    }

    if (!serviceOnline) {
      toast.error("Service d'impression non disponible");
      return;
    }

    setLoading(true);
    try {
      const payload: printService.PrintReceiptPayload = {
        receiptNo: `POS-${Date.now().toString().slice(-6)}`,
        cashier: cashier,
        storeName: storeName,
        total: calculateTotal(),
        tax: tax > 0 ? calculateTax() : undefined,
        discount: discount > 0 ? calculateDiscount() : undefined,
        paymentMethod: paymentMethod,
        note: note || undefined,
        items: items.map(item => ({
          name: item.name,
          qty: item.qty,
          price: item.price
        }))
      };

      await printService.printReceipt(payload);
      toast.success("✅ Ticket imprimé avec succès !");
      await fetchStatus();
    } catch (error: any) {
      toast.error(error.message || "❌ Erreur lors de l'impression");
    } finally {
      setLoading(false);
    }
  };

  const handleTestPrint = async () => {
    if (!serviceOnline) {
      toast.error("Service d'impression non disponible");
      return;
    }

    setLoading(true);
    try {
      await printService.sendTestPrint();
      toast.success("✅ Test d'impression réussi !");
      await fetchStatus();
    } catch (error: any) {
      toast.error(error.message || "❌ Erreur lors du test");
    } finally {
      setLoading(false);
    }
  };

  const handleSaveConfig = async (newConfig: PrinterConfig) => {
    if (!serviceOnline) {
      toast.error("Service d'impression non disponible");
      return;
    }

    setLoading(true);
    try {
      await printService.savePrinterConfig(newConfig as any);
      toast.success("✅ Configuration sauvegardée");
      setConfig(newConfig);
      await fetchPorts();
      await fetchStatus();
    } catch (error: any) {
      toast.error(error.message || "❌ Erreur de sauvegarde");
    } finally {
      setLoading(false);
    }
  };

  return (
    <div className="min-h-screen bg-gradient-to-br from-slate-900 via-purple-900 to-slate-900">
      <Toaster richColors position="top-right" />
      
      <div className="container mx-auto px-4 py-8 max-w-6xl">
        {/* Header */}
        <div className="flex justify-between items-center mb-8 flex-wrap gap-4">
          <div className="flex items-center gap-3">
            <Printer className="w-8 h-8 text-purple-400" />
            <h1 className="text-2xl font-bold text-white">POS Print Service</h1>
          </div>
          <div className="flex items-center gap-4 flex-wrap">
            <div className="flex items-center gap-2 text-sm">
              <span className={`w-2 h-2 rounded-full ${
                !serviceOnline ? "bg-red-400" :
                status?.status === "idle" ? "bg-green-400" :
                status?.status === "printing" ? "bg-yellow-400 animate-pulse" :
                "bg-red-400"
              }`} />
              <span className="text-gray-300">
                {!serviceOnline ? "Service hors ligne" :
                 status?.status === "idle" ? "Prêt" :
                 status?.status === "printing" ? "Impression..." :
                 "Erreur"}
              </span>
              {status && (
                <span className="text-gray-500 text-xs">
                  ({status.mode} • {status.totalPrinted} tickets)
                </span>
              )}
            </div>
            <button
              onClick={() => { checkService(); fetchStatus(); fetchPorts(); }}
              className="p-2 rounded-lg bg-white/10 hover:bg-white/20 transition-colors"
              title="Rafraîchir"
            >
              <RefreshCw className="w-4 h-4 text-gray-300" />
            </button>
          </div>
        </div>

        {/* Tabs */}
        <div className="flex gap-2 mb-6 bg-white/5 rounded-lg p-1">
          <button
            onClick={() => setActiveTab("receipt")}
            className={`flex-1 flex items-center justify-center gap-2 px-4 py-2 rounded-lg transition-colors ${
              activeTab === "receipt"
                ? "bg-purple-500 text-white"
                : "text-gray-400 hover:text-white hover:bg-white/10"
            }`}
          >
            <Receipt className="w-4 h-4" />
            Ticket
          </button>
          <button
            onClick={() => setActiveTab("config")}
            className={`flex-1 flex items-center justify-center gap-2 px-4 py-2 rounded-lg transition-colors ${
              activeTab === "config"
                ? "bg-purple-500 text-white"
                : "text-gray-400 hover:text-white hover:bg-white/10"
            }`}
          >
            <Settings className="w-4 h-4" />
            Configuration
          </button>
        </div>

        {activeTab === "receipt" ? (
          // Receipt Tab - (code inchangé)
          <div className="grid grid-cols-1 lg:grid-cols-2 gap-6">
            {/* Left Panel */}
            <div className="space-y-4">
              <div className="bg-white/10 backdrop-blur-lg rounded-xl p-6 border border-white/10">
                <h2 className="text-lg font-semibold text-white mb-4">Informations</h2>
                
                <div className="space-y-3">
                  <div>
                    <label className="flex items-center gap-2 text-sm text-gray-300 mb-1">
                      <Store className="w-4 h-4" />
                      Magasin
                    </label>
                    <input
                      type="text"
                      value={storeName}
                      onChange={(e) => setStoreName(e.target.value)}
                      className="w-full px-3 py-2 bg-white/5 border border-white/10 rounded-lg text-white focus:outline-none focus:border-purple-400"
                    />
                  </div>

                  <div>
                    <label className="flex items-center gap-2 text-sm text-gray-300 mb-1">
                      <User className="w-4 h-4" />
                      Caissier
                    </label>
                    <input
                      type="text"
                      value={cashier}
                      onChange={(e) => setCashier(e.target.value)}
                      className="w-full px-3 py-2 bg-white/5 border border-white/10 rounded-lg text-white focus:outline-none focus:border-purple-400"
                    />
                  </div>

                  <div>
                    <label className="flex items-center gap-2 text-sm text-gray-300 mb-1">
                      <CreditCard className="w-4 h-4" />
                      Moyen de paiement
                    </label>
                    <select
                      value={paymentMethod}
                      onChange={(e) => setPaymentMethod(e.target.value)}
                      className="w-full px-3 py-2 bg-white/5 border border-white/10 rounded-lg text-white focus:outline-none focus:border-purple-400"
                    >
                      <option value="Espèces">Espèces</option>
                      <option value="Carte bancaire">Carte bancaire</option>
                      <option value="Virement">Virement</option>
                      <option value="Chèque">Chèque</option>
                    </select>
                  </div>

                  <div className="grid grid-cols-2 gap-3">
                    <div>
                      <label className="flex items-center gap-2 text-sm text-gray-300 mb-1">
                        <Percent className="w-4 h-4" />
                        TVA (%)
                      </label>
                      <input
                        type="number"
                        value={tax}
                        onChange={(e) => setTax(Number(e.target.value))}
                        min="0"
                        max="100"
                        className="w-full px-3 py-2 bg-white/5 border border-white/10 rounded-lg text-white focus:outline-none focus:border-purple-400"
                      />
                    </div>
                    <div>
                      <label className="flex items-center gap-2 text-sm text-gray-300 mb-1">
                        <DollarSign className="w-4 h-4" />
                        Remise (%)
                      </label>
                      <input
                        type="number"
                        value={discount}
                        onChange={(e) => setDiscount(Number(e.target.value))}
                        min="0"
                        max="100"
                        className="w-full px-3 py-2 bg-white/5 border border-white/10 rounded-lg text-white focus:outline-none focus:border-purple-400"
                      />
                    </div>
                  </div>

                  <div>
                    <label className="flex items-center gap-2 text-sm text-gray-300 mb-1">
                      <FileText className="w-4 h-4" />
                      Note
                    </label>
                    <textarea
                      value={note}
                      onChange={(e) => setNote(e.target.value)}
                      rows={2}
                      className="w-full px-3 py-2 bg-white/5 border border-white/10 rounded-lg text-white focus:outline-none focus:border-purple-400 resize-none"
                      placeholder="Note supplémentaire..."
                    />
                  </div>

                  <button
                    onClick={handleTestPrint}
                    disabled={loading || !serviceOnline}
                    className="w-full py-2 bg-white/5 border border-white/10 text-gray-300 rounded-lg hover:bg-white/10 transition-colors disabled:opacity-50 disabled:cursor-not-allowed"
                  >
                    🖨️ Imprimer une page de test
                  </button>
                </div>
              </div>
            </div>

            {/* Right Panel */}
            <div className="space-y-4">
              <div className="bg-white/10 backdrop-blur-lg rounded-xl p-6 border border-white/10">
                <div className="flex justify-between items-center mb-4">
                  <h2 className="text-lg font-semibold text-white">Articles</h2>
                  <button
                    onClick={handleAddItem}
                    className="px-3 py-1 bg-purple-500 text-white text-sm rounded-lg hover:bg-purple-600 transition-colors"
                  >
                    + Ajouter
                  </button>
                </div>

                <div className="space-y-2 max-h-80 overflow-y-auto">
                  {items.map((item) => (
                    <div key={item.id} className="flex gap-2 items-center bg-white/5 rounded-lg p-2">
                      <input
                        type="text"
                        value={item.name}
                        onChange={(e) => handleItemChange(item.id, "name", e.target.value)}
                        className="flex-1 px-2 py-1 bg-transparent border border-white/10 rounded text-white text-sm focus:outline-none focus:border-purple-400"
                        placeholder="Article"
                      />
                      <input
                        type="number"
                        value={item.qty}
                        onChange={(e) => handleItemChange(item.id, "qty", Number(e.target.value))}
                        min="1"
                        className="w-14 px-1 py-1 bg-transparent border border-white/10 rounded text-white text-sm text-center focus:outline-none focus:border-purple-400"
                      />
                      <input
                        type="number"
                        value={item.price}
                        onChange={(e) => handleItemChange(item.id, "price", Number(e.target.value))}
                        min="0"
                        step="0.01"
                        className="w-24 px-1 py-1 bg-transparent border border-white/10 rounded text-white text-sm text-right focus:outline-none focus:border-purple-400"
                        placeholder="0.00"
                      />
                      <button
                        onClick={() => handleRemoveItem(item.id)}
                        className="p-1 text-red-400 hover:text-red-300 hover:bg-red-500/10 rounded transition-colors"
                      >
                        ✕
                      </button>
                    </div>
                  ))}
                  {items.length === 0 && (
                    <div className="text-center text-gray-500 py-8">
                      Aucun article. Cliquez sur "+ Ajouter"
                    </div>
                  )}
                </div>

                <div className="mt-4 pt-4 border-t border-white/10">
                  <div className="flex justify-between text-white">
                    <span>Sous-total</span>
                    <span>{calculateSubtotal().toFixed(2)} MAD</span>
                  </div>
                  {tax > 0 && (
                    <div className="flex justify-between text-gray-300 text-sm">
                      <span>TVA ({tax}%)</span>
                      <span>{calculateTax().toFixed(2)} MAD</span>
                    </div>
                  )}
                  {discount > 0 && (
                    <div className="flex justify-between text-gray-300 text-sm">
                      <span>Remise ({discount}%)</span>
                      <span>-{calculateDiscount().toFixed(2)} MAD</span>
                    </div>
                  )}
                  <div className="flex justify-between text-xl font-bold text-white mt-2 pt-2 border-t border-white/10">
                    <span>TOTAL</span>
                    <span>{calculateTotal().toFixed(2)} MAD</span>
                  </div>
                </div>

                <button
                  onClick={handlePrint}
                  disabled={loading || items.length === 0 || !serviceOnline}
                  className="w-full mt-4 py-3 bg-gradient-to-r from-purple-500 to-pink-500 text-white font-semibold rounded-lg hover:from-purple-600 hover:to-pink-600 transition-all disabled:opacity-50 disabled:cursor-not-allowed flex items-center justify-center gap-2"
                >
                  {loading ? (
                    <>
                      <Loader2 className="w-5 h-5 animate-spin" />
                      Impression...
                    </>
                  ) : (
                    <>
                      <Printer className="w-5 h-5" />
                      Imprimer le ticket
                    </>
                  )}
                </button>
              </div>
            </div>
          </div>
        ) : (
          // Config Tab
          <div className="bg-white/10 backdrop-blur-lg rounded-xl p-6 border border-white/10">
            <h2 className="text-lg font-semibold text-white mb-4">Configuration de l'imprimante</h2>
            
            <div className="space-y-4 max-w-lg">
              <div>
                <label className="block text-sm text-gray-300 mb-1">Mode d'impression</label>
                <select
                  value={config.mode}
                  onChange={(e) => setConfig({ ...config, mode: e.target.value })}
                  className="w-full px-3 py-2 bg-white/5 border border-white/10 rounded-lg text-white focus:outline-none focus:border-purple-400"
                >
                  <option value="simulate">🖥️ Simulation (HTML/JSON)</option>
                  <option value="usb">🔌 USB Direct</option>
                  <option value="serial">🔌 Série (COM)</option>
                  <option value="network">🌐 Réseau (TCP/IP)</option>
                </select>
              </div>

              {(config.mode === "usb" || config.mode === "serial") && (
                <div>
                  <label className="block text-sm text-gray-300 mb-1">Port</label>
                  <div className="flex gap-2">
                    <select
                      value={config.portName || ""}
                      onChange={(e) => setConfig({ ...config, portName: e.target.value })}
                      className="flex-1 px-3 py-2 bg-white/5 border border-white/10 rounded-lg text-white focus:outline-none focus:border-purple-400"
                    >
                      <option value="">Sélectionnez un port</option>
                      {ports.map((port, index) => (
                        <option key={port.name || `port-${index}`} value={port.name || ''}>
                          {port.label || port.name || 'Port inconnu'}
                        </option>
                      ))}
                    </select>
                    <button
                      onClick={detectPrinter}
                      disabled={scanning}
                      className="px-4 py-2 bg-purple-500 text-white rounded-lg hover:bg-purple-600 transition-colors disabled:opacity-50 flex items-center gap-2 whitespace-nowrap"
                    >
                      {scanning ? (
                        <Loader2 className="w-4 h-4 animate-spin" />
                      ) : (
                        <Search className="w-4 h-4" />
                      )}
                      Détecter
                    </button>
                  </div>
                  
                  {/* Status de détection */}
                  {detectionStatus && (
                    <div className={`mt-2 p-2 rounded text-sm ${
                      detectionStatus.includes('✅') ? 'bg-green-500/20 text-green-300' :
                      detectionStatus.includes('❌') ? 'bg-red-500/20 text-red-300' :
                      detectionStatus.includes('ℹ️') ? 'bg-blue-500/20 text-blue-300' :
                      'bg-yellow-500/20 text-yellow-300'
                    }`}>
                      {detectionStatus}
                    </div>
                  )}

                  {ports.length === 0 && !scanning && (
                    <p className="text-xs text-yellow-400 mt-1">
                      ⚠️ Aucun port détecté. Vérifiez la connexion de l'imprimante et cliquez sur "Détecter".
                    </p>
                  )}
                  {ports.length > 0 && (
                    <p className="text-xs text-green-400 mt-1">
                      ✅ {ports.length} port(s) disponible(s) pour l'impression
                    </p>
                  )}
                </div>
              )}

              {config.mode === "serial" && (
                <div>
                  <label className="block text-sm text-gray-300 mb-1">Baud Rate</label>
                  <select
                    value={config.baudRate || 9600}
                    onChange={(e) => setConfig({ ...config, baudRate: Number(e.target.value) })}
                    className="w-full px-3 py-2 bg-white/5 border border-white/10 rounded-lg text-white focus:outline-none focus:border-purple-400"
                  >
                    <option value="9600">9600</option>
                    <option value="19200">19200</option>
                    <option value="38400">38400</option>
                    <option value="57600">57600</option>
                    <option value="115200">115200</option>
                  </select>
                </div>
              )}

              {config.mode === "network" && (
                <>
                  <div>
                    <label className="block text-sm text-gray-300 mb-1">Hôte (IP)</label>
                    <input
                      type="text"
                      value={config.host || ""}
                      onChange={(e) => setConfig({ ...config, host: e.target.value })}
                      className="w-full px-3 py-2 bg-white/5 border border-white/10 rounded-lg text-white focus:outline-none focus:border-purple-400"
                      placeholder="192.168.1.100"
                    />
                  </div>
                  <div>
                    <label className="block text-sm text-gray-300 mb-1">Port</label>
                    <input
                      type="number"
                      value={config.port || 9100}
                      onChange={(e) => setConfig({ ...config, port: Number(e.target.value) })}
                      className="w-full px-3 py-2 bg-white/5 border border-white/10 rounded-lg text-white focus:outline-none focus:border-purple-400"
                    />
                  </div>
                </>
              )}

              {config.mode === "simulate" && (
                <>
                  <div>
                    <label className="flex items-center gap-2 text-sm text-gray-300 mb-1">
                      <input
                        type="checkbox"
                        checked={config.autoOpenBrowser !== false}
                        onChange={(e) => setConfig({ ...config, autoOpenBrowser: e.target.checked })}
                        className="w-4 h-4 rounded border-white/10 bg-white/5 text-purple-500 focus:ring-purple-500"
                      />
                      Ouvrir automatiquement dans le navigateur
                    </label>
                  </div>
                  <div>
                    <label className="block text-sm text-gray-300 mb-1">Dossier de sortie</label>
                    <input
                      type="text"
                      value={config.simulateOutputDir || "./receipts"}
                      onChange={(e) => setConfig({ ...config, simulateOutputDir: e.target.value })}
                      className="w-full px-3 py-2 bg-white/5 border border-white/10 rounded-lg text-white focus:outline-none focus:border-purple-400"
                    />
                  </div>
                </>
              )}

              <div className="flex gap-3">
                <button
                  onClick={() => handleSaveConfig(config)}
                  disabled={loading}
                  className="flex-1 py-3 bg-purple-500 text-white font-semibold rounded-lg hover:bg-purple-600 transition-colors disabled:opacity-50 disabled:cursor-not-allowed flex items-center justify-center gap-2"
                >
                  {loading ? (
                    <>
                      <Loader2 className="w-5 h-5 animate-spin" />
                      Sauvegarde...
                    </>
                  ) : (
                    <>
                      <CheckCircle className="w-5 h-5" />
                      Enregistrer
                    </>
                  )}
                </button>
                <button
                  onClick={() => { checkService(); fetchPorts(); }}
                  disabled={loading}
                  className="px-4 py-3 bg-white/5 text-gray-300 rounded-lg hover:bg-white/10 transition-colors"
                >
                  <RefreshCw className="w-5 h-5" />
                </button>
              </div>

              <div className="mt-4 p-3 bg-white/5 rounded-lg">
                <p className="text-xs text-gray-400">
                  Status du service: {serviceOnline ? "✅ Connecté" : "❌ Hors ligne"}
                  {status && ` • Mode: ${status.mode} • Tickets: ${status.totalPrinted}`}
                </p>
                <p className="text-xs text-gray-500 mt-1">
                  Ports détectés: {ports.length > 0 ? ports.map(p => p.label || p.name).join(", ") : "Aucun"}
                </p>
              </div>
            </div>
          </div>
        )}
      </div>
    </div>
  );
}