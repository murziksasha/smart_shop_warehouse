/**
 * Node built-in test runner (wave 38). Run: node --test src/lib/moneyCalc.test.mjs
 * Mirrors moneyCalc.ts pure logic.
 */
import { test } from 'node:test'
import assert from 'node:assert/strict'

function lineSum(price, qty, discountPercent = 0) {
  return Math.round(price * qty * (1 - discountPercent / 100) * 100) / 100
}

function cartTotal(lines, partnerDiscountPercent = 0, bonus = 0, gift = 0) {
  const base = lines.reduce((s, l) => s + lineSum(l.price, l.quantity, l.discountPercent ?? 0), 0)
  const afterPartner = Math.round(base * (1 - partnerDiscountPercent / 100) * 100) / 100
  return Math.max(0, Math.round((afterPartner - bonus - gift) * 100) / 100)
}

function changeDue(paidCash, total) {
  return Math.max(0, Math.round((paidCash - total) * 100) / 100)
}

test('lineSum with discount', () => {
  assert.equal(lineSum(100, 1, 10), 90)
  assert.equal(lineSum(50, 2, 0), 100)
})

test('cartTotal partner + bonus', () => {
  assert.equal(cartTotal([{ price: 100, quantity: 1 }], 10, 5, 0), 85)
})

test('changeDue', () => {
  assert.equal(changeDue(200, 150.5), 49.5)
  assert.equal(changeDue(50, 100), 0)
})
