/** Formats a price: -16.4 becomes "-$16.40". */
export const dollars = (value: number, decimals = 2) =>
  (value < 0 ? '-' : '') + '$' + Math.abs(value).toFixed(decimals)
