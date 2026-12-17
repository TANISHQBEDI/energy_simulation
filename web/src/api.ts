// The shapes of the data sent by the C# API.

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

/** Gets actual and simulated prices for one day. Throws an Error with a readable message if it fails. */
export async function getComparison(day: string): Promise<Comparison> {
  const response = await fetch(`/days/${day}/comparison`)

  if (response.status === 404) {
    const body = await response.json()
    throw new Error(body.error)
  }
  if (!response.ok) {
    throw new Error('Could not reach the API. Check that it is running.')
  }
  return response.json()
}
