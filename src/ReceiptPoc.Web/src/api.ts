import axios, { AxiosError } from 'axios'

// The read has a time limit (20 s on the server) plus upload time, so the upload gets a longer timeout than the default.
export const http = axios.create({ baseURL: '/api', timeout: 15_000 })
export const UPLOAD_TIMEOUT_MS = 60_000

export interface Rules { extensions: string[]; maxSizeBytes: number; maxPdfPages: number }

export interface ReadResponse {
  fileId: string
  qrContent: string | null
  nationalId: string | null
  status: number
  statusName: string
  reason: string | null
  durationMs: number
}

export interface NumberFields {
  receiptFileId: string | null
  qrContent: string | null
  nationalId: string | null
  nationalIdStatus: number
  nationalIdStatusName: string
  canUploadReceipt: boolean
}

export interface Asset extends NumberFields {
  id: string
  status: 'Draft' | 'Approved'
  name: string
  activeEditId: string | null
}

export interface Edit extends NumberFields {
  id: string
  assetId: string
  status: 'Open' | 'Approved' | 'Cancelled'
  name: string
}

export interface Attempt {
  id: number; editVersionId: string | null; at: string; by: string; cycle: string; method: string
  status: number; statusName: string; reason: string | null; numberFound: string | null; numberCleared: string | null
  durationMs: number | null; detail: string | null
}

export const getRules = () => http.get<Rules>('/receipts/rules').then(r => r.data)

export const uploadReceipt = (file: File, assetId: string, editId: string | null, signal: AbortSignal) => {
  const form = new FormData()
  form.append('file', file)
  form.append('assetId', assetId)
  if (editId) form.append('editId', editId)
  return http.post<ReadResponse>('/receipts', form, { signal, timeout: UPLOAD_TIMEOUT_MS }).then(r => r.data)
}

export const deleteReceipt = (fileId: string) => http.delete(`/receipts/${fileId}`)

/** A readable message from a failed call: the server's own message, else a generic one. */
export function errorText(e: unknown): string {
  if (e instanceof AxiosError) {
    const d = e.response?.data as { message?: string; refusal?: string } | undefined
    if (d?.refusal) return refusalText(d.refusal)
    if (d?.message) return d.message
    if (e.code === 'ECONNABORTED') return 'انتهت مهلة الطلب.'
    if (!e.response) return 'تعذر الاتصال بالخادم.'
  }
  return 'حدث خطأ غير متوقع.'
}

export function refusalText(code: string): string {
  switch (code) {
    case 'UnsupportedType': return 'نوع الملف غير مسموح به.'
    case 'TooLarge': return 'حجم الملف أكبر من المسموح.'
    case 'TooManyPages': return 'عدد صفحات الملف أكبر من المسموح.'
    case 'TooManyPixels': return 'أبعاد الصورة أكبر من المسموح.'
    case 'EncryptedPdf': return 'ملف PDF محمي بكلمة مرور ولا يمكن قراءته.'
    case 'Empty': return 'الملف فارغ.'
    default: return 'تعذر فتح الملف.'
  }
}
