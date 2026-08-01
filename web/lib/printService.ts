/**
 * printService.ts
 * Communicates with the local POSPrintService running on localhost:5000
 */

export const PRINT_SERVICE_URL = 'http://localhost:5000';

export interface OrderItem {
  name: string;
  qty: number;
  price: number;
}

export interface PrintReceiptPayload {
  receiptNo: string;
  cashier: string;
  storeName: string;
  total: number;
  tax?: number;
  discount?: number;
  paymentMethod?: string;
  note?: string;
  items: OrderItem[];
}

export interface ServiceStatus {
  status: string;
  mode: string;
  totalPrinted: number;
  lastPrintTime: string | null;
}

export async function checkServiceOnline(): Promise<boolean> {
  try {
    const res = await fetch(`${PRINT_SERVICE_URL}/`, {
      signal: AbortSignal.timeout(2000),
    });
    return res.ok;
  } catch {
    return false;
  }
}

export async function getServiceStatus(): Promise<ServiceStatus | null> {
  try {
    const res = await fetch(`${PRINT_SERVICE_URL}/status`, {
      signal: AbortSignal.timeout(3000),
    });
    return res.ok ? res.json() : null;
  } catch {
    return null;
  }
}

export async function printReceipt(payload: PrintReceiptPayload): Promise<void> {
  const res = await fetch(`${PRINT_SERVICE_URL}/print`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload),
    signal: AbortSignal.timeout(15_000),
  });

  if (!res.ok) {
    const body = await res.json().catch(() => ({ error: res.statusText }));
    throw new Error(body.error ?? 'Print failed');
  }
}

export async function sendTestPrint(): Promise<void> {
  const res = await fetch(`${PRINT_SERVICE_URL}/test-print`, {
    method: 'POST',
    signal: AbortSignal.timeout(15_000),
  });
  if (!res.ok) {
    const body = await res.json().catch(() => ({ error: res.statusText }));
    throw new Error(body.error ?? 'Test print failed');
  }
}

export async function getAvailablePorts(): Promise<{ name: string; type: string; label: string }[]> {
  const res = await fetch(`${PRINT_SERVICE_URL}/ports`, { signal: AbortSignal.timeout(5000) });
  if (!res.ok) throw new Error('Could not fetch ports');
  const data = await res.json();
  return data.ports;
}

export async function savePrinterConfig(cfg: Record<string, unknown>): Promise<void> {
  const res = await fetch(`${PRINT_SERVICE_URL}/config`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(cfg),
    signal: AbortSignal.timeout(5000),
  });
  if (!res.ok) {
    const body = await res.json().catch(() => ({ error: res.statusText }));
    throw new Error(body.error ?? 'Config save failed');
  }
}
