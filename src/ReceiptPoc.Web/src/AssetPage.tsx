import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { errorText, http, type Asset, type Attempt, type Edit } from './api'
import { Step2Form } from './Step2Form'
import { STATUS_AR, prettyQr } from './texts'

const CYCLE_AR: Record<string, string> = { Registration: 'التسجيل', EditCycle: 'دورة التعديل', Reset: 'إعادة التعيين' }
const METHOD_AR: Record<string, string> = { Receipt: 'إيصال', Reset: 'إعادة تعيين' }

export function AssetPage({ id }: { id: string }) {
  const qc = useQueryClient()
  const [notice, setNotice] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  const asset = useQuery({ queryKey: ['asset', id], queryFn: () => http.get<Asset>(`/assets/${id}`).then(r => r.data) })
  const editId = asset.data?.activeEditId ?? null
  const edit = useQuery({
    queryKey: ['edit', editId], enabled: !!editId,
    queryFn: () => http.get<Edit>(`/edits/${editId}`).then(r => r.data),
  })
  const attempts = useQuery({
    queryKey: ['attempts', id],
    queryFn: () => http.get<Attempt[]>(`/assets/${id}/national-id/attempts`).then(r => r.data),
  })

  const refresh = () => Promise.all([
    qc.invalidateQueries({ queryKey: ['asset', id] }),
    qc.invalidateQueries({ queryKey: ['edit'] }),
    qc.invalidateQueries({ queryKey: ['attempts', id] }),
    qc.invalidateQueries({ queryKey: ['assets'] }),
  ])
  const act = (fn: () => Promise<unknown>) => useMutation({
    mutationFn: fn,
    onMutate: () => setError(null),
    onSuccess: refresh,
    onError: e => setError(errorText(e)),
  })

  const startEdit = act(() => http.post(`/assets/${id}/edits`))
  const cancelEdit = act(() => http.post(`/edits/${editId}/cancel`))
  const reset = act(() => http.post(`/assets/${id}/national-id/reset`))

  if (asset.isLoading) return <p className="hint">جارٍ التحميل…</p>
  if (!asset.data) return <p className="error">الأصل غير موجود.</p>
  const a = asset.data
  const onApproved = () => { setNotice('تم الاعتماد.'); setError(null) }

  return (
    <div className="stack">
      <div className="titlebar">
        <a href="#/" className="link">← كل الأصول</a>
        <h1>{a.name || 'أصل جديد'}</h1>
        <span className={`pill ${a.status === 'Approved' ? 'ok' : ''}`}>{a.status === 'Approved' ? 'معتمد' : 'مسودة'}</span>
      </div>

      {notice && <div className="banner ok">{notice}</div>}
      {error && <div className="banner bad">{error}</div>}

      {a.status === 'Draft' && (
        <Step2Form key={`${a.id}:${a.receiptFileId}:${a.nationalIdStatus}`} kind="asset" target={a} assetId={a.id} editId={null} onApproved={onApproved} />
      )}

      {a.status === 'Approved' && !editId && (
        <div className="card">
          <h2>بيانات الأصل</h2>
          <dl className="facts">
            <dt>الاسم</dt><dd>{a.name}</dd>
            <dt>QR Code</dt><dd><textarea className="dim qr-json" dir="ltr" readOnly rows={6} value={prettyQr(a.qrContent)} /></dd>
            <dt>الرقم القومي العقاري</dt><dd><input className="dim num" dir="ltr" readOnly value={a.nationalId ?? ''} /></dd>
            <dt>حالة الرقم</dt><dd>{STATUS_AR[a.nationalIdStatus]}</dd>
          </dl>
          <div className="actions">
            <button className="btn primary" onClick={() => startEdit.mutate()} disabled={startEdit.isPending}>بدء تعديل</button>
            {a.nationalId && (
              <button className="btn danger" disabled={reset.isPending}
                onClick={() => { if (confirm('سيتم مسح الرقم ومحتوى QR وربط الإيصال فوراً دون اعتماد. هل أنت متأكد؟')) reset.mutate() }}>
                إعادة تعيين الرقم
              </button>
            )}
          </div>
        </div>
      )}

      {a.status === 'Approved' && editId && edit.data && (
        <Step2Form
          key={`${edit.data.id}:${edit.data.receiptFileId}:${edit.data.nationalIdStatus}`}
          kind="edit" target={edit.data} assetId={a.id} editId={editId}
          onApproved={onApproved} onCancelEdit={() => cancelEdit.mutate()}
        />
      )}

      <div className="card">
        <h2>سجل محاولات الرقم</h2>
        {attempts.data && attempts.data.length === 0 && <p className="hint">لا توجد محاولات بعد.</p>}
        {attempts.data && attempts.data.length > 0 && (
          <div className="table-wrap">
            <table>
              <thead><tr><th>الوقت</th><th>الدورة</th><th>الطريقة</th><th>الحالة</th><th>السبب</th><th>الرقم</th><th>المدة</th></tr></thead>
              <tbody>
                {attempts.data.map(x => (
                  <tr key={x.id}>
                    <td dir="ltr">{new Date(x.at + 'Z').toLocaleTimeString('en-GB')}</td>
                    <td>{CYCLE_AR[x.cycle] ?? x.cycle}</td>
                    <td>{METHOD_AR[x.method] ?? x.method}</td>
                    <td>{x.status} · {STATUS_AR[x.status]}</td>
                    <td dir="ltr">{x.reason ?? x.detail ?? ''}</td>
                    <td dir="ltr" className="num">{x.numberFound ?? (x.numberCleared ? `مُسح: ${x.numberCleared}` : '')}</td>
                    <td dir="ltr">{x.durationMs != null ? `${x.durationMs} ms` : ''}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </div>
  )
}
