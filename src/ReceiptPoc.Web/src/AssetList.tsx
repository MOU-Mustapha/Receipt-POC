import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { errorText, http, type Asset } from './api'
import { STATUS_AR } from './texts'

export function AssetList() {
  const qc = useQueryClient()
  const list = useQuery({ queryKey: ['assets'], queryFn: () => http.get<Asset[]>('/assets').then(r => r.data) })
  const create = useMutation({
    mutationFn: () => http.post<Asset>('/assets', { name: 'أصل جديد' }).then(r => r.data),
    onSuccess: a => { qc.invalidateQueries({ queryKey: ['assets'] }); location.hash = `#/asset/${a.id}` },
  })

  return (
    <div className="stack">
      <div className="titlebar">
        <h1>الأصول</h1>
        <button className="btn primary" onClick={() => create.mutate()} disabled={create.isPending}>+ أصل جديد</button>
      </div>
      {create.isError && <div className="banner bad">{errorText(create.error)}</div>}
      {list.isError && <div className="banner bad">{errorText(list.error)} تأكد من تشغيل الـ API.</div>}
      <div className="card">
        {list.data?.length === 0 && <p className="hint">لا توجد أصول. ابدأ بإنشاء أصل جديد.</p>}
        {!!list.data?.length && (
          <div className="table-wrap">
            <table>
              <thead><tr><th>الاسم</th><th>الحالة</th><th>الرقم القومي العقاري</th><th>حالة الرقم</th><th /></tr></thead>
              <tbody>
                {list.data.map(a => (
                  <tr key={a.id}>
                    <td>{a.name}</td>
                    <td>{a.status === 'Approved' ? 'معتمد' : 'مسودة'}</td>
                    <td dir="ltr" className="num">{a.nationalId ?? ''}</td>
                    <td>{STATUS_AR[a.nationalIdStatus]}</td>
                    <td><a className="link" href={`#/asset/${a.id}`}>فتح</a></td>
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
