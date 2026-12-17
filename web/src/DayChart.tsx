import { CartesianGrid, Legend, Line, LineChart, ReferenceLine, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'

type Series = {
  key: string // which field of each row to draw
  name: string
  color: string
}

type Props<Row> = {
  rows: Row[]
  series: Series[]
  format: (value: number, decimals?: number) => string // how to write a value, for example dollars
  height?: number
}

// "2026-12-12T04:05:00" -> "04:05". Cutting the text keeps market time, whatever the viewer's time zone.
const clockTime = (time: string) => time.slice(11, 16)

/** Draws one or more lines across a trading day. */
export function DayChart<Row extends { time: string }>({ rows, series, format, height = 380 }: Props<Row>) {
  // Label the axis every 3 hours: 06:00, 09:00, and so on.
  const ticks = rows
    .map((row) => row.time)
    .filter((time) => time.slice(14, 16) === '00' && Number(time.slice(11, 13)) % 3 === 0)

  return (
    <ResponsiveContainer width="100%" height={height}>
      <LineChart data={rows} margin={{ top: 8, right: 16, bottom: 0, left: 0 }}>
        <CartesianGrid vertical={false} stroke="var(--grid)" />
        <XAxis dataKey="time" ticks={ticks} tickFormatter={clockTime} stroke="var(--muted)" tickLine={false} />
        <YAxis tickFormatter={(value) => format(value, 0)} stroke="var(--muted)" tickLine={false} axisLine={false} width={80} />
        <ReferenceLine y={0} stroke="var(--muted)" />
        <Tooltip
          labelFormatter={(time) => clockTime(String(time))}
          formatter={(value) => format(Number(value))}
          contentStyle={{ background: 'var(--surface)', border: '1px solid var(--grid)', borderRadius: 6 }}
          itemStyle={{ color: 'var(--text)' }}
        />
        {series.length > 1 && (
          <Legend verticalAlign="top" align="left" iconType="plainline" height={32} formatter={(name) => <span className="legend">{name}</span>} />
        )}
        {series.map((s) => (
          <Line key={s.key} name={s.name} dataKey={s.key} stroke={s.color} strokeWidth={2} dot={false} isAnimationActive={false} />
        ))}
      </LineChart>
    </ResponsiveContainer>
  )
}
