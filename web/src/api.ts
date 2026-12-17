// The shapes of the data sent by the C# API.

// What generators are assumed to ask for: the bid they really sent, or their running cost.
export type PriceModel = 'Bids' | 'Costs'

export type PricePoint = {
  time: string // end of the interval in market time, for example "2026-12-12T04:05:00"
  actual: number // $/MWh
  simulated: number // $/MWh
}

export type Comparison = {
  runId: number
  day: string
  mae: number
  prices: PricePoint[]
}

export type BatteryPoint = {
  time: string
  priceWithout: number // $/MWh
  priceWith: number // $/MWh
  batteryMw: number // positive = discharging, negative = charging
  storedMwh: number
}

export type BatteryResult = {
  day: string
  powerMw: number
  capacityMwh: number
  costWithout: number // $ for the whole day
  costWith: number
  intervals: BatteryPoint[]
}

/** Gets actual and simulated prices for one day. */
export const getComparison = (day: string, model: PriceModel) =>
  getJson<Comparison>(`/days/${day}/comparison?model=${model}`)

/** Simulates one day with and without an extra battery. */
export const getBattery = (day: string, powerMw: number, capacityMwh: number) =>
  getJson<BatteryResult>(`/days/${day}/battery?powerMw=${powerMw}&capacityMwh=${capacityMwh}`)

// Throws an Error with a readable message if the request fails.
async function getJson<T>(url: string): Promise<T> {
  const response = await fetch(url)

  if (!response.ok) {
    // Our API explains a problem as { error: "..." }. Other failures, such as an API that is
    // stopped or out of date, send no explanation, so show a general message instead.
    const body = await response.json().catch(() => null)
    throw new Error(body?.error ?? 'The API could not answer. Check that it is running, and restart it if its code has changed.')
  }
  return response.json()
}
