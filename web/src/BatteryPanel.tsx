import { useState, type FormEvent } from 'react'
import { getBattery, type BatteryResult } from './api'
import { DayChart } from './DayChart'
import { average, dollars, megawattHours } from './format'

// The API sends positive MW for discharging and negative MW for charging.
function batteryAction(mw: number) {
  if (mw === 0) return 'Idle'
  return (mw > 0 ? 'Discharging ' : 'Charging ') + Math.abs(mw).toFixed(1) + ' MW'
}

/** Asks "what if Victoria had one more battery?" for the chosen day. */
export function BatteryPanel({ day }: { day: string }) {
  const [power, setPower] = useState('200')
  const [capacity, setCapacity] = useState('400')
  const [result, setResult] = useState<BatteryResult>()
  const [error, setError] = useState('')
  const [running, setRunning] = useState(false)

  async function run(event: FormEvent) {
    event.preventDefault() // stops the browser from reloading the page
    setRunning(true)
    setError('')
    try {
      setResult(await getBattery(day, Number(power), Number(capacity)))
    } catch (problem) {
      setResult(undefined)
      setError((problem as Error).message)
    } finally {
      setRunning(false)
    }
  }

  return (
    <section>
      <h2>What if Victoria had another battery?</h2>
      <p className="intro">
        Finds the cheapest way to charge and discharge it over the day, then compares the two simulations. This part
        always uses running costs, not bids.
      </p>

      <form className="controls" onSubmit={run}>
        <label>
          Power (MW)
          <input type="number" min="1" max="5000" required value={power} onChange={(e) => setPower(e.target.value)} />
        </label>
        <label>
          Capacity (MWh)
          <input type="number" min="1" max="50000" required value={capacity} onChange={(e) => setCapacity(e.target.value)} />
        </label>
        <button disabled={running}>{running ? 'Running…' : 'Run'}</button>
      </form>

      {error && <p role="alert">{error}</p>}
      {result && <BatteryResults result={result} faded={running} />}
    </section>
  )
}

function BatteryResults({ result, faded }: { result: BatteryResult; faded: boolean }) {
  const { intervals } = result
  const saving = result.costWithout - result.costWith
  const unused = intervals.every((i) => i.storedMwh === 0)

  return (
    <div className={faded ? 'faded' : ''}>
      <p>
        <strong>
          {result.powerMw.toLocaleString('en-AU')} MW / {megawattHours(result.capacityMwh)} battery
        </strong>
      </p>

      {unused && (
        <p>
          The battery was not used. On this day, the gap between cheap and expensive power was too small to cover the
          energy lost in storage.
        </p>
      )}

      <dl className="stats">
        <div>
          <dt>Generation cost saved</dt>
          <dd>{dollars(saving, 0)}</dd>
        </div>
        <div>
          <dt>Average price without it</dt>
          <dd>{dollars(average(intervals.map((i) => i.priceWithout)))}</dd>
        </div>
        <div>
          <dt>Average price with it</dt>
          <dd>{dollars(average(intervals.map((i) => i.priceWith)))}</dd>
        </div>
      </dl>

      <h3>Simulated price</h3>
      <DayChart
        rows={intervals}
        format={dollars}
        height={300}
        series={[
          { key: 'priceWithout', name: 'Without the battery', color: 'var(--simulated)' },
          { key: 'priceWith', name: 'With the battery', color: 'var(--battery)' },
        ]}
      />

      <h3>Energy stored in the battery</h3>
      <DayChart
        rows={intervals}
        format={megawattHours}
        height={220}
        series={[{ key: 'storedMwh', name: 'Stored', color: 'var(--battery)' }]}
      />

      <p className="note">
        The battery knows the whole day in advance, so this is the best possible saving. It is based on generation
        costs, not real bids, and it is not the profit a battery owner would make.
      </p>

      <details>
        <summary>Show the battery numbers</summary>
        <table>
          <thead>
            <tr>
              <th>Interval ending</th>
              <th>Price without</th>
              <th>Price with</th>
              <th>Battery</th>
              <th>Stored (MWh)</th>
            </tr>
          </thead>
          <tbody>
            {intervals.map((i) => (
              <tr key={i.time}>
                <td>{i.time.slice(0, 16).replace('T', ' ')}</td>
                <td>{dollars(i.priceWithout)}</td>
                <td>{dollars(i.priceWith)}</td>
                <td>{batteryAction(i.batteryMw)}</td>
                <td>{i.storedMwh.toFixed(1)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </details>
    </div>
  )
}
