/**
 * The order request for moving the line at `from` to where the line at `to` is:
 * every current position once, in the sequence the lines will have.
 */
export function moved(count: number, from: number, to: number): number[] {
  const order = Array.from({ length: count }, (_, position) => position)
  order.splice(from, 1)
  order.splice(to, 0, from)
  return order
}
