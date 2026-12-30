import { useRef, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import axios from 'axios'
import { deleteReceipt, errorText, getRules, uploadReceipt, type ReadResponse } from './api'
import { ScanOverlay } from './ScanOverlay'

export interface ReceiptState {
  fileId: string
  fileName: string
  qrContent: string | null
  nationalId: string | null
  status: number
  reason: string | null
}

interface Props {
  assetId: string
  editId: string | null
  disabled: boolean
  /** The file id already saved with the asset/edit (its row is consumed and must not be deleted). */
  savedFileId: string | null
  receipt: ReceiptState | null
  onChange: (r: ReceiptState | null) => void
  onBusy: (busy: boolean) => void
}

type Row =
  | { phase: 'idle' }
  | { phase: 'reading'; file: File }
  | { phase: 'done'; file: File }
  | { phase: 'error'; file: File; message: string }

const mb = (b: number) => (b / 1024 / 1024).toFixed(b % (1024 * 1024) === 0 ? 0 : 1)

export function ReceiptSection({ assetId, editId, savedFileId, receipt, disabled, onChange, onBusy }: Props) {
  const rules = useQuery({ queryKey: ['rules'], queryFn: getRules, staleTime: Infinity })
  const [row, setRow] = useState<Row>({ phase: 'idle' })
  const [pickError, setPickError] = useState<string | null>(null)
  const [overlay, setOverlay] = useState<{ phase: 'scanning' | 'reveal'; number: string | null } | null>(null)
  const input = useRef<HTMLInputElement>(null)
  // Only the latest upload may fill the fields: every request gets a number, answers from older ones are ignored.
  const latest = useRef(0)
  const ctrl = useRef<AbortController | null>(null)

  const dropUnconsumed = () => {
    if (receipt && receipt.fileId !== savedFileId) deleteReceipt(receipt.fileId).catch(() => {})
  }

  const cancelInFlight = () => {
    ctrl.current?.abort()
    ctrl.current = null
    latest.current++
    onBusy(false)
    setOverlay(null)
  }

  const start = (file: File) => {
    dropUnconsumed()                       // replace: the old unconsumed file is deleted
    onChange(null)
    const id = ++latest.current
    const c = new AbortController()
    ctrl.current?.abort()
    ctrl.current = c
    setRow({ phase: 'reading', file })
    setOverlay({ phase: 'scanning', number: null })
    onBusy(true)

    uploadReceipt(file, assetId, editId, c.signal)
      .then((res: ReadResponse) => {
        if (id !== latest.current) {         // a late answer for a replaced/cancelled file: ignore it and tidy up
          deleteReceipt(res.fileId).catch(() => {})
          return
        }
        onChange({
          fileId: res.fileId, fileName: file.name, qrContent: res.qrContent, nationalId: res.nationalId,
          status: res.status, reason: res.reason,
        })
        setRow({ phase: 'done', file })
        onBusy(false)
        setOverlay({ phase: 'reveal', number: res.nationalId })
        setTimeout(() => { if (id === latest.current) setOverlay(null) }, 1600)
      })
      .catch(e => {
        if (axios.isCancel(e) || id !== latest.current) return
        setRow({ phase: 'error', file, message: errorText(e) })
        onBusy(false)
        setOverlay(null)
      })
  }

  const pick = (file: File | undefined) => {
    if (!file || !rules.data) return
    setPickError(null)
    const ext = '.' + (file.name.split('.').pop() ?? '').toLowerCase()
    if (!rules.data.extensions.includes(ext)) {
      setPickError(`نوع الملف غير مسموح به. الأنواع المسموحة: ${rules.data.extensions.join('، ')}`)
      return
    }
    if (file.size > rules.data.maxSizeBytes) {
      setPickError(`حجم الملف أكبر من الحد المسموح (${mb(rules.data.maxSizeBytes)} ميجابايت).`)
      return
    }
    start(file)
  }

  const remove = () => {
    cancelInFlight()
    dropUnconsumed()
    onChange(null)
    setRow({ phase: 'idle' })
    setPickError(null)
    if (input.current) input.current.value = ''
  }

  const reading = row.phase === 'reading'
  const hasFile = row.phase !== 'idle' || receipt !== null

  return (
    <div className="receipt-section">
      <label className="lbl">إيصال الكهرباء <span className="opt">(اختياري)</span></label>

      {disabled ? (
        <p className="note">تم تثبيت الرقم العقاري لهذا الأصل، ولا يمكن رفع إيصال جديد.</p>
      ) : (
        <>
          <div className="receipt-row">
            <input
              ref={input} type="file" hidden
              accept={rules.data?.extensions.join(',')}
              onChange={e => { pick(e.target.files?.[0]); e.target.value = '' }}
            />
            {!hasFile && (
              <button type="button" className="btn" disabled={!rules.data} onClick={() => input.current?.click()}>
                اختيار ملف الإيصال
              </button>
            )}
            {hasFile && (
              <div className={`file-chip ${row.phase}`}>
                <span className="file-name">{row.phase !== 'idle' ? row.file.name : receipt?.fileName ?? 'الإيصال المحفوظ'}</span>
                {reading && <span className="chip-state">جارٍ القراءة…</span>}
                {row.phase === 'done' && <span className="chip-state ok">تمت القراءة</span>}
                {row.phase === 'error' && <span className="chip-state bad">{row.message}</span>}
                {row.phase === 'error' && (
                  <button type="button" className="link" onClick={() => start(row.file)}>إعادة المحاولة</button>
                )}
                {!reading && row.phase !== 'error' && (
                  <button type="button" className="link" onClick={() => input.current?.click()}>استبدال</button>
                )}
                <button type="button" className="link danger" onClick={remove}>إزالة</button>
              </div>
            )}
          </div>
          {rules.data && (
            <p className="hint">
              {rules.data.extensions.join(' ')} · حتى {mb(rules.data.maxSizeBytes)} ميجابايت · حتى {rules.data.maxPdfPages} صفحة لملف PDF
            </p>
          )}
          {pickError && <p className="error">{pickError}</p>}
        </>
      )}

      {overlay && (
        <ScanOverlay phase={overlay.phase} number={overlay.number} onCancel={remove} />
      )}
    </div>
  )
}
