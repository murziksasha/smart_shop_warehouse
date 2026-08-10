/** Pure helpers for unit tests / POS (wave 38). */

export function lineSum(price: number, qty: number, discountPercent = 0): number {
  return Math.round(price * qty * (1 - discountPercent / 100) * 100) / 100
}

export function cartTotal(
  lines: { price: number; quantity: number; discountPercent?: number }[],
  partnerDiscountPercent = 0,
  bonus = 0,
  gift = 0,
): number {
  const base = lines.reduce(
    (s, l) => s + lineSum(l.price, l.quantity, l.discountPercent ?? 0),
    0,
  )
  const afterPartner = Math.round(base * (1 - partnerDiscountPercent / 100) * 100) / 100
  return Math.max(0, Math.round((afterPartner - bonus - gift) * 100) / 100)
}

export function changeDue(paidCash: number, total: number): number {
  return Math.max(0, Math.round((paidCash - total) * 100) / 100)
}
