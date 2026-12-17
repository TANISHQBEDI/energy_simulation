/** Formats money: -1234.5 becomes "-$1,234.50". */
export const dollars = (value: number, decimals = 2) =>
  (value < 0 ? '-' : '') + '$' + withCommas(Math.abs(value), decimals)

/** Formats stored energy: 1234.5 becomes "1,235 MWh". */
export const megawattHours = (value: number) => withCommas(value, 0) + ' MWh'

export const average = (values: number[]) => values.reduce((sum, value) => sum + value, 0) / values.length

const withCommas = (value: number, decimals: number) =>
  value.toLocaleString('en-AU', { minimumFractionDigits: decimals, maximumFractionDigits: decimals })
