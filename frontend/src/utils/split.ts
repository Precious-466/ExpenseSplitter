import type { Expense, SplitType } from '../types';

// All sums are done in whole cents, because decimals such as 0.1 + 0.2 aren't exact in JavaScript.
export const toCents = (value: string | undefined) => Math.round((parseFloat(value ?? '') || 0) * 100);
export const toAmount = (cents: number) => (cents / 100).toFixed(2);
export const formatCents = (cents: number) => `$${toAmount(Math.abs(cents))}`;

/**
 * Previews each person's share, using the same rounding as SplitCalculator on the server:
 * equal splits give spare cents to the first people, percentages give the difference to the last.
 */
export function previewShares(totalCents: number, splitType: SplitType, inputs: (string | undefined)[]): number[] {
  if (splitType === 'Exact') return inputs.map(toCents);

  if (splitType === 'Equal') {
    const base = Math.floor(totalCents / inputs.length);
    const spare = totalCents - base * inputs.length;
    return inputs.map((_, i) => base + (i < spare ? 1 : 0));
  }

  const hundredths = inputs.map(toCents); // 33.33% becomes 3333
  const shares = hundredths.map((h) => Math.round((totalCents * h) / 10000));
  if (hundredths.reduce((sum, h) => sum + h, 0) === 10000)
    shares[shares.length - 1] += totalCents - shares.reduce((sum, c) => sum + c, 0);
  return shares;
}

/**
 * Turns saved shares back into what the user typed. Only amounts are stored, so percentages are
 * worked out again, and the last one absorbs rounding so that they still add up to 100.
 */
export function getSplitValues(expense: Expense): Record<number, string> {
  if (expense.splitType === 'Equal') return {};
  if (expense.splitType === 'Exact')
    return Object.fromEntries(expense.shares.map((s) => [s.userId, s.amountOwed.toFixed(2)]));

  let left = 10000;
  return Object.fromEntries(
    expense.shares.map((s, i) => {
      const isLast = i === expense.shares.length - 1;
      const hundredths = isLast ? left : Math.round((s.amountOwed / expense.amount) * 10000);
      left -= hundredths;
      return [s.userId, toAmount(hundredths)];
    }),
  );
}
