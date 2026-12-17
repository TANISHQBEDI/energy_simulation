import { useEffect, useState } from 'react'
import { getComparison, type Comparison } from './api'
import { BatteryPanel } from './BatteryPanel'
import { DayChart } from './DayChart'
import { average, dollars } from './format'
import './App.css'

// The latest answer from the API: either data or an error, and the day it belongs to.
type Result = { day: string; data?: Comparison; error?: string }


function App() {
  const [day, setDay] = useState('2026-12-12')
  const [result, setResult] = useState<Result>()

  // Runs whenever the chosen day changes.
  useEffect(() => {
    let outOfDate = false // becomes true if another day is chosen before this one arrives

    getComparison(day)
      .then((data) => !outOfDate && setResult({ day, data }))
      .catch((error: Error) => !outOfDate && setResult({ day, error: error.message }))

    return () => {
      outOfDate = true
    }
  }, [day])

  const loading = result?.day !== day
  const data = result?.data

  return (
    <main>
      <h1>Victoria electricity prices</h1>
      <p className="intro">Actual market prices compared with a least-cost simulation, every 5 minutes.</p>

      <label className="picker">
        Trading day
        <input type="date" value={day} onChange={(event) => event.target.value && setDay(event.target.value)} />
      </label>

      {loading && !data && <p>Loading…</p>}
      {!loading && result.error && <p role="alert">{result.error}</p>}

      {data && (
        <div className={loading ? 'faded' : ''}>
          <dl className="stats">
            <div>
              <dt>Average error (MAE)</dt>
              <dd>{dollars(data.mae)}</dd>
            </div>
            <div>
              <dt>Average actual price</dt>
              <dd>{dollars(average(data.prices.map((p) => p.actual)))}</dd>
            </div>
            <div>
              <dt>Average simulated price</dt>
              <dd>{dollars(average(data.prices.map((p) => p.simulated)))}</dd>
            </div>
          </dl>

          <DayChart
            rows={data.prices}
            format={dollars}
            series={[
              { key: 'actual', name: 'Actual price', color: 'var(--actual)' },
              { key: 'simulated', name: 'Simulated price', color: 'var(--simulated)' },
            ]}
          />
          <p className="note">
            Prices are in $/MWh. Times are market time (AEST). A trading day runs from 04:05 to 04:00 the next day.
          </p>

          <details>
            <summary>Show the numbers</summary>
            <table>
              <thead>
                <tr>
                  <th>Interval ending</th>
                  <th>Actual</th>
                  <th>Simulated</th>
                </tr>
              </thead>
              <tbody>
                {data.prices.map((p) => (
                  <tr key={p.time}>
                    <td>{p.time.slice(0, 16).replace('T', ' ')}</td>
                    <td>{dollars(p.actual)}</td>
                    <td>{dollars(p.simulated)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </details>
        </div>
      )}

      {/* The key gives each day a fresh panel, so an old result never shows under a new day. */}
      {!loading && data && <BatteryPanel key={day} day={day} />}
    </main>
  )
}

export default App
