import { StrictMode, useEffect, useState } from 'react'
import { createRoot } from 'react-dom/client'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { AssetList } from './AssetList'
import { AssetPage } from './AssetPage'
import './styles.css'

const client = new QueryClient({ defaultOptions: { queries: { retry: false, refetchOnWindowFocus: false } } })

function App() {
  const [hash, setHash] = useState(location.hash)
  useEffect(() => {
    const on = () => setHash(location.hash)
    window.addEventListener('hashchange', on)
    return () => window.removeEventListener('hashchange', on)
  }, [])
  const m = /^#\/asset\/([0-9a-f-]{36})$/i.exec(hash)

  return (
    <>
      <header className="top">
        <a href="#/" className="brand">قراءة إيصال الكهرباء <small>نموذج تجريبي</small></a>
      </header>
      <main>{m ? <AssetPage key={m[1]} id={m[1]} /> : <AssetList />}</main>
    </>
  )
}

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <QueryClientProvider client={client}><App /></QueryClientProvider>
  </StrictMode>,
)
