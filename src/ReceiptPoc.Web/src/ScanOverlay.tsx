import { useEffect, useMemo, useRef, useState } from 'react'

const N = 25 // modules per side of the decorative code
const STEPS = ['تجهيز صورة الإيصال', 'البحث عن رمز QR', 'قراءة النص المطبوع', 'التحقق من الرقم']
const LEN = 16

const inFinder = (r: number, c: number) =>
  (r < 8 && c < 8) || (r < 8 && c >= N - 8) || (r >= N - 8 && c < 8)

function finderOn(r: number, c: number) {
  // 7x7 finder (ring + 3x3 core) whose top-left module is at (or, oc); the 8th row/column is the white separator
  const or = r < 8 ? 0 : N - 7
  const oc = c < 8 ? 0 : N - 7
  const lr = r - or
  const lc = c - oc
  if (lr < 0 || lr > 6 || lc < 0 || lc > 6) return false
  const edge = lr === 0 || lr === 6 || lc === 0 || lc === 6
  const core = lr >= 2 && lr <= 4 && lc >= 2 && lc <= 4
  return edge || core
}

const rnd = () => String(Math.floor(Math.random() * 10))

interface Props {
  phase: 'scanning' | 'reveal'
  /** Shown when the read is revealed: the real number, or null when nothing was found. */
  number: string | null
  onCancel: () => void
}

/**
 * Full-screen "scanning" scene shown while the server reads the receipt, so the wait feels short.
 * It is decoration only: the step text and the spinning digits are not progress and are random.
 */
export function ScanOverlay({ phase, number, onCancel }: Props) {
  const reduced = useMemo(() => window.matchMedia?.('(prefers-reduced-motion: reduce)').matches ?? false, [])
  const [modules, setModules] = useState<boolean[]>(() =>
    Array.from({ length: N * N }, (_, i) => (inFinder(Math.floor(i / N), i % N) ? finderOn(Math.floor(i / N), i % N) : Math.random() < 0.48)),
  )
  const [digits, setDigits] = useState<string[]>(() => Array.from({ length: LEN }, rnd))
  const [locked, setLocked] = useState(0)
  const [step, setStep] = useState(0)
  const [elapsed, setElapsed] = useState(0)
  const start = useRef(Date.now())

  // shimmering modules
  useEffect(() => {
    if (reduced || phase !== 'scanning') return
    const t = setInterval(() => {
      setModules(m => m.map((v, i) => (inFinder(Math.floor(i / N), i % N) ? v : Math.random() < 0.1 ? !v : v)))
    }, 240)
    return () => clearInterval(t)
  }, [reduced, phase])

  // spinning digits that lock one by one (never all: the real result decides the end)
  useEffect(() => {
    if (phase !== 'scanning') return
    const spin = setInterval(() => setDigits(d => d.map((x, i) => (i < locked ? x : rnd()))), reduced ? 600 : 70)
    const lock = setInterval(() => setLocked(l => Math.min(l + 1, LEN - 3)), 1100)
    return () => { clearInterval(spin); clearInterval(lock) }
  }, [phase, locked, reduced])

  // reveal: settle on the real number, or let the digits fall away
  useEffect(() => {
    if (phase !== 'reveal') return
    if (number) {
      const target = number.padEnd(LEN, ' ').slice(0, LEN).split('')
      let i = 0
      const t = setInterval(() => {
        i++
        setDigits(d => d.map((x, k) => (k < i ? target[k] : rnd() === x ? x : rnd())))
        setLocked(i)
        if (i >= LEN) clearInterval(t)
      }, 38)
      return () => clearInterval(t)
    }
    setLocked(0)
    setDigits(Array.from({ length: LEN }, () => '·'))
  }, [phase, number])

  useEffect(() => {
    const t = setInterval(() => setStep(s => (s + 1) % STEPS.length), 2200)
    const e = setInterval(() => setElapsed((Date.now() - start.current) / 1000), 100)
    return () => { clearInterval(t); clearInterval(e) }
  }, [])

  const found = phase === 'reveal' && number !== null
  const missed = phase === 'reveal' && number === null

  return (
    <div className={`scan-overlay ${phase} ${found ? 'found' : ''} ${missed ? 'missed' : ''}`} role="status" aria-live="polite">
      <div className="scan-aurora" aria-hidden />
      <div className="scan-stage">
        <div className="scan-code">
          <svg viewBox={`0 0 ${N} ${N}`} shapeRendering="crispEdges" aria-hidden>
            {modules.map((on, i) =>
              on ? <rect key={i} x={i % N} y={Math.floor(i / N)} width="1" height="1" /> : null,
            )}
          </svg>
          <div className="scan-beam" />
          <i className="corner tl" /><i className="corner tr" /><i className="corner bl" /><i className="corner br" />
        </div>

        <div className="scan-digits" dir="ltr" aria-label={found ? number ?? '' : 'جارٍ القراءة'}>
          {digits.map((d, i) => (
            <span key={i} className={i < locked ? 'cell lock' : 'cell'}>{d}</span>
          ))}
        </div>

        <div className="scan-text">
          {phase === 'scanning' && <>
            <strong key={step} className="scan-step">{STEPS[step]}…</strong>
            <span className="scan-sub">نقرأ الإيصال بعناية حتى لا يُؤخذ رقم غير مؤكد</span>
          </>}
          {found && <strong className="scan-step">تمت قراءة الرقم ✓</strong>}
          {missed && <strong className="scan-step">لم نعثر على رقم مؤكد</strong>}
        </div>

        <div className="scan-foot">
          <span dir="ltr">{elapsed.toFixed(1)} s</span>
          {phase === 'scanning' && <button type="button" className="btn ghost" onClick={onCancel}>إلغاء</button>}
        </div>
      </div>
    </div>
  )
}
