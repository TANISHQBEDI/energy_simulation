import { CartesianGrid, Legend, Line, LineChart, ReferenceLine, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import type { PricePoint } from './api'
import { dollars } from './format'

// "2026-12-12T04:05:00" -> "04:05". Cutting the text keeps market time, whatever the viewer's time zone.
const clockTime = (time: string) => time.slice(11, 16)

export function PriceChart({ prices }: { prices: PricePoint[] }) {
  // Label the axis every 3 hours: 06:00, 09:00, and so on.
  const ticks = prices
    .map((p) => p.time)
    .filter((time) => time.slice(14, 16) === '00' && Number(time.slice(11, 13)) % 3 === 0)

  return (
    <ResponsiveContainer width="100%" height={380}>
      <LineChart data={prices} margin={{ top: 8, right: 16, bottom: 0, left: 0 }}>
        <CartesianGrid vertical={false} stroke="var(--grid)" />
        <XAxis dataKey="time" ticks={ticks} tickFormatter={clockTime} stroke="var(--muted)" tickLine={false} />
        <YAxis tickFormatter={(value) => dollars(value, 0)} stroke="var(--muted)" tickLine={false} axisLine={false} width={64} />
        <ReferenceLine y={0} stroke="var(--muted)" />
        <Tooltip
          labelFormatter={(time) => clockTime(String(time))}
          formatter={(value) => dollars(Number(value))}
          contentStyle={{ background: 'var(--surface)', border: '1px solid var(--grid)', borderRadius: 6 }}
          itemStyle={{ color: 'var(--text)' }}
        />
        <Legend verticalAlign="top" align="left" iconType="plainline" height={32} formatter={(name) => <span className="legend">{name}</span>} />
        <Line name="Actual price" dataKey="actual" stroke="var(--actual)" strokeWidth={2} dot={false} isAnimationActive={false} />
        <Line name="Simulated price" dataKey="simulated" stroke="var(--simulated)" strokeWidth={2} dot={false} isAnimationActive={false} />
      </LineChart>
    </ResponsiveContainer>
  )
}
