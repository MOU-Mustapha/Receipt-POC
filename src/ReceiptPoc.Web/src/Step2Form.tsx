import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { errorText, http, type Asset, type Edit } from './api'
import { ReceiptSection, type ReceiptState } from './ReceiptSection'
import { STATUS_AR, prettyQr, reasonText } from './texts'

interface Props {
  kind: 'asset' | 'edit'
  target: Asset | Edit
  assetId: string
  editId: string | null
  onApproved: () => void
  onCancelEdit?: () => void
}

interface FormValues { name: string }

const hasNumber = (s: number) => s === 1 || s === 2 || s === 3

/**
 * The asset form: the name, the receipt section, the two read-only (dimmed) fields, Save and Approve.
 * The two fields are display-only: they are never part of the save body, which carries only the name and the receipt's file id.
 */
export function Step2Form({ kind, target, assetId, editId, onApproved, onCancelEdit }: Props) {
  const qc = useQueryClient()
  const base = kind === 'asset' ? `/assets/${assetId}` : `/edits/${editId}`

  const { register, handleSubmit, reset, formState: { isDirty } } = useForm<FormValues>({ defaultValues: { name: target.name } })

  const initial: ReceiptState | null = target.receiptFileId
    ? { fileId: target.receiptFileId, fileName: 'الإيصال المحفوظ', qrContent: target.qrContent, nationalId: target.nationalId, status: target.nationalIdStatus, reason: null }
    : null
  const [receipt, setReceipt] = useState<ReceiptState | null>(initial)
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState<string | null>(null)

  const numberLocked = hasNumber(target.nationalIdStatus)
  const dirty = isDirty || (receipt?.fileId ?? null) !== (target.receiptFileId ?? null)

  const refresh = () => Promise.all([
    qc.invalidateQueries({ queryKey: ['asset', assetId] }),
    qc.invalidateQueries({ queryKey: ['edit'] }),
    qc.invalidateQueries({ queryKey: ['attempts', assetId] }),
    qc.invalidateQueries({ queryKey: ['assets'] }),
  ])

  const save = useMutation({
    mutationFn: (v: FormValues) => http.put(base, { ...v, receiptFileId: receipt?.fileId ?? null }).then(r => r.data),
    onSuccess: async (saved: Asset | Edit) => {
      reset({ name: saved.name })
      setMessage('تم الحفظ.')
      await refresh()
    },
    onError: e => setMessage(errorText(e)),
  })

  const approve = useMutation({
    mutationFn: () => http.post(`${base}/approve`).then(r => r.data),
    onSuccess: async () => { await refresh(); onApproved() },
    onError: e => setMessage(errorText(e)),
  })

  const shownQr = numberLocked ? target.qrContent : receipt?.qrContent ?? null
  const shownNid = numberLocked ? target.nationalId : receipt?.nationalId ?? null
  const nothingFound = !busy && !numberLocked && receipt !== null && receipt.nationalId === null

  return (
    <form className="card" onSubmit={handleSubmit(v => { setMessage(null); save.mutate(v) })} noValidate>
      <h2>{kind === 'asset' ? 'بيانات الأصل' : 'تعديل الأصل'}</h2>

      <div className="grid">
        <div className="field">
          <label htmlFor="name" className="lbl">اسم الأصل</label>
          <input id="name" {...register('name')} />
        </div>
      </div>

      <ReceiptSection
        key={target.receiptFileId ?? 'none'}
        assetId={assetId} editId={editId}
        savedFileId={target.receiptFileId}
        receipt={receipt} disabled={numberLocked}
        onChange={setReceipt} onBusy={setBusy}
      />

      <div className="grid">
        <div className="field">
          <label className="lbl">QR Code</label>
          {busy
            ? <div className="dim skeleton" aria-busy>جارٍ القراءة…</div>
            : <textarea className="dim qr-json" dir="ltr" readOnly tabIndex={-1} rows={6} value={prettyQr(shownQr)} aria-readonly />}
        </div>
        <div className="field">
          <label className="lbl">الرقم القومي العقاري</label>
          {busy
            ? <div className="dim skeleton" aria-busy>جارٍ القراءة…</div>
            : <input className="dim num" dir="ltr" readOnly tabIndex={-1} value={shownNid ?? ''} aria-readonly />}
        </div>
      </div>

      {nothingFound && <div className="notfound"><p>{reasonText(receipt?.reason ?? null)}</p></div>}
      {target.nationalIdStatus !== 0 && <p className="hint">حالة الرقم المحفوظة: {STATUS_AR[target.nationalIdStatus]}</p>}

      <div className="actions">
        <button className="btn primary" type="submit" disabled={busy || save.isPending || !dirty}>
          {save.isPending ? 'جارٍ الحفظ…' : 'حفظ'}
        </button>
        <button className="btn success" type="button" disabled={busy || dirty || approve.isPending} onClick={() => { setMessage(null); approve.mutate() }}>
          {kind === 'asset' ? 'اعتماد الأصل' : 'اعتماد التعديل'}
        </button>
        {kind === 'edit' && <button className="btn ghost" type="button" disabled={busy} onClick={onCancelEdit}>إلغاء التعديل</button>}
        {dirty && !busy && <span className="hint">احفظ التغييرات قبل الاعتماد.</span>}
        {message && <span className={save.isError || approve.isError ? 'error' : 'ok-text'}>{message}</span>}
      </div>
    </form>
  )
}
