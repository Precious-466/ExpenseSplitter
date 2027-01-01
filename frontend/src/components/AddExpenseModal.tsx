import { useState, type FormEvent } from 'react';
import { expensesApi } from '../api/endpoints';
import { getErrorMessage } from '../api/errors';
import type { Expense, ExpenseCategory, GroupMember, SplitType } from '../types';
import { formatCents, getSplitValues, previewShares, toAmount, toCents } from '../utils/split';
import ExpenseResult from './ExpenseResult';

interface Props {
  groupId: number;
  members: GroupMember[];
  currentUserId: number;
  expense?: Expense; // set when editing an existing expense
  onClose: () => void;
  onSaved: () => void;
}

// 'own': everyone paid for themselves. 'several': people put in different amounts. A number: that person paid it all.
type Payer = 'own' | 'several' | number;

interface Fix {
  label: string;
  apply: () => void;
}

const CATEGORIES: ExpenseCategory[] = ['Food', 'Transport', 'Accommodation', 'Utilities', 'Entertainment', 'Shopping', 'Other'];

const SPLIT_OPTIONS: { type: SplitType; label: string }[] = [
  { type: 'Equal', label: 'Equally' },
  { type: 'Exact', label: 'By amount' },
  { type: 'Percentage', label: 'By percent' },
];

const headingStyle = 'block text-sm font-semibold text-ink-900 dark:text-paper-100';
const labelStyle = 'block text-sm font-medium text-ink-600 dark:text-ink-100 mb-1';
const rowStyle = 'flex items-center gap-3 bg-paper-100 dark:bg-ink-900 rounded-md px-3 py-2';
const amountInputStyle =
  'w-28 rounded-md border border-paper-300 dark:border-ink-600 dark:bg-ink-800 dark:text-paper-100 px-2 py-1 text-sm font-mono-nums focus:outline-none focus:ring-2 focus:ring-moss-400';

function getPayer(expense?: Expense): Payer {
  if (!expense) return 'own';
  if (expense.payments.length > 0) return 'several';
  return expense.paidByUserId ?? 'own';
}

function Choice({ label, active, onClick }: { label: string; active: boolean; onClick: () => void }) {
  return (
    <button
      type="button"
      aria-pressed={active}
      onClick={onClick}
      className={`px-3.5 py-1.5 text-sm font-medium rounded-full border transition-colors ${
        active
          ? 'bg-moss-600 text-paper-50 border-moss-600'
          : 'text-ink-600 dark:text-ink-100 border-paper-300 dark:border-ink-600 hover:border-moss-400'
      }`}
    >
      {label}
    </button>
  );
}

function Problem({ message, fixes, isHint }: { message: string; fixes: Fix[]; isHint?: boolean }) {
  return (
    <div className="mt-2 space-y-2">
      <p role="status" className={`text-sm ${isHint ? 'text-ink-600 dark:text-ink-100' : 'text-rust-600 dark:text-rust-400'}`}>{message}</p>
      <div className="flex flex-wrap gap-2">
        {fixes.map((fix) => (
          <button
            key={fix.label}
            type="button"
            onClick={fix.apply}
            className="text-xs font-semibold text-moss-700 dark:text-moss-400 border border-moss-600 hover:bg-moss-500/10 rounded-full px-3 py-1 transition-colors"
          >
            {fix.label}
          </button>
        ))}
      </div>
    </div>
  );
}

export default function AddExpenseModal({ groupId, members, currentUserId, expense, onClose, onSaved }: Props) {
  const [description, setDescription] = useState(expense?.description ?? '');
  const [amount, setAmount] = useState(expense ? String(expense.amount) : '');
  const [category, setCategory] = useState<ExpenseCategory>(expense?.category ?? 'Food');
  const [payer, setPayer] = useState<Payer>(getPayer(expense));
  const [paidValues, setPaidValues] = useState<Record<number, string>>(
    Object.fromEntries((expense?.payments ?? []).map((p) => [p.userId, p.amount.toFixed(2)])),
  );
  const [splitType, setSplitType] = useState<SplitType>(expense?.splitType ?? 'Equal');
  const [splitValues, setSplitValues] = useState<Record<number, string>>(expense ? getSplitValues(expense) : {});
  const [includedIds, setIncludedIds] = useState<Set<number>>(new Set((expense?.shares ?? members).map((m) => m.userId)));
  const [splitOpen, setSplitOpen] = useState(
    expense !== undefined && (expense.splitType !== 'Equal' || expense.shares.length !== members.length),
  );
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(false);

  const totalCents = toCents(amount);
  const included = members.filter((m) => includedIds.has(m.userId));
  const shares = previewShares(totalCents, splitType, included.map((m) => splitValues[m.userId]));
  const shareByUser = new Map(included.map((m, i) => [m.userId, shares[i]]));
  const sharedCents = shares.reduce((sum, c) => sum + c, 0);
  const percentLeft = 10000 - included.reduce((sum, m) => sum + toCents(splitValues[m.userId]), 0);
  const paidCents = members.reduce((sum, m) => sum + toCents(paidValues[m.userId]), 0);

  const getPaid = (userId: number) => {
    if (payer === 'own') return shareByUser.get(userId) ?? 0;
    if (payer === 'several') return toCents(paidValues[userId]);
    return payer === userId ? totalCents : 0;
  };

  // --- Problems that stop the expense from being saved, each with one-click fixes ---

  const fix = (label: string, change: () => void): Fix => ({
    label,
    apply: () => {
      setError('');
      change();
    },
  });
  const changeTotalTo = (cents: number) =>
    fix(`${totalCents > 0 ? 'Change' : 'Set'} the total to ${formatCents(cents)}`, () => setAmount(toAmount(cents)));

  const getPaidProblem = () => {
    if (payer !== 'several' || paidCents === totalCents) return null;
    const left = totalCents - paidCents;
    const fixes: Fix[] = [];
    // If exactly one person is still blank, they most likely paid the rest.
    const blank = members.filter((m) => toCents(paidValues[m.userId]) === 0);
    if (left > 0 && blank.length === 1)
      fixes.push(
        fix(`${blank[0].name} paid the other ${formatCents(left)}`, () =>
          setPaidValues((prev) => ({ ...prev, [blank[0].userId]: toAmount(left) })),
        ),
      );
    if (paidCents > 0) fixes.push(changeTotalTo(paidCents));
    const message =
      left > 0
        ? `${formatCents(left)} of the ${formatCents(totalCents)} is still missing.`
        : `That's ${formatCents(left)} more than the total.`;
    return { message: totalCents > 0 ? message : 'Enter the total amount at the top.', fixes };
  };

  const getSplitProblem = () => {
    if (included.length === 0)
      return {
        message: 'Tick at least one person.',
        fixes: [fix('Include everyone', () => setIncludedIds(new Set(members.map((m) => m.userId))))],
      };
    if (splitType === 'Equal') return null;

    const isPercent = splitType === 'Percentage';
    const left = isPercent ? percentLeft : totalCents - sharedCents;
    if (left === 0) return null;
    const format = (value: number) => (isPercent ? `${Math.abs(value) / 100}%` : formatCents(value));

    const fixes: Fix[] = [];
    const blank = included.filter((m) => toCents(splitValues[m.userId]) === 0);
    if (left > 0 && blank.length === 1)
      fixes.push(
        fix(`${blank[0].name} takes the other ${format(left)}`, () =>
          setSplitValues((prev) => ({ ...prev, [blank[0].userId]: toAmount(left) })),
        ),
      );
    if (!isPercent && sharedCents > 0) fixes.push(changeTotalTo(sharedCents));
    fixes.push(fix('Split equally', () => setSplitType('Equal')));
    return { message: left > 0 ? `${format(left)} is not assigned to anyone yet.` : `That's ${format(left)} too much.`, fixes };
  };

  const paidProblem = getPaidProblem();
  const splitProblem = getSplitProblem();
  // People often type what they paid here instead of under "Who paid?", so offer to move the numbers across.
  const maybePaid =
    splitType === 'Exact' && payer !== 'several' && !splitProblem && new Set(shares).size > 1
      ? {
          message: 'These are the amounts people should pay. If this is what they actually paid:',
          fixes: [
            fix('Move these to "Who paid?" and share equally', () => {
              setPaidValues(Object.fromEntries(included.map((m) => [m.userId, splitValues[m.userId] ?? ''])));
              setPayer('several');
              setSplitType('Equal');
            }),
          ],
        }
      : null;
  const showSplit = splitOpen || splitProblem !== null;

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setError('');
    if (!description.trim()) return setError('Enter what this expense was for.');
    if (paidProblem) return setError(`Who paid? ${paidProblem.message}`);
    if (splitProblem) return setError(`How is it shared? ${splitProblem.message}`);

    setLoading(true);
    try {
      const data = {
        description,
        amount: totalCents / 100,
        category,
        splitType,
        paidByUserId: typeof payer === 'number' ? payer : null,
        participants: included.map((m) => ({
          userId: m.userId,
          value: splitType === 'Equal' ? null : toCents(splitValues[m.userId]) / 100,
        })),
        payments: payer === 'several' ? members.map((m) => ({ userId: m.userId, amount: getPaid(m.userId) / 100 })) : [],
      };
      if (expense) await expensesApi.update(groupId, expense.id, data);
      else await expensesApi.create(groupId, data);
      onSaved();
    } catch (err) {
      setError(getErrorMessage(err, 'Could not save expense. Check the amounts and try again.'));
    } finally {
      setLoading(false);
    }
  };

  const describePayer = () => {
    if (payer === 'own') return 'Each person paid for themselves, so no one owes anything.';
    if (payer === 'several') return 'Type how much each person paid.';
    return `${members.find((m) => m.userId === payer)?.name} paid the whole bill. The others pay them back.`;
  };

  const describeSplit = () => {
    if (splitType === 'Exact') return 'Different amount for each person';
    if (splitType === 'Percentage') return 'Different percentage for each person';
    const people = included.length === members.length ? `all ${members.length} people` : included.map((m) => m.name).join(', ');
    const each = totalCents > 0 && included.length > 0 ? ` · ${formatCents(shares[shares.length - 1])} each` : '';
    return `Equally between ${people}${each}`;
  };

  return (
    <div className="fixed inset-0 bg-ink-950/50 backdrop-blur-sm flex px-4 z-50 overflow-y-auto py-8">
      <div className="m-auto w-full max-w-lg paper-card p-6 pt-7">
        <h2 className="font-display text-lg font-semibold text-ink-900 dark:text-paper-100 mb-4">{expense ? 'Edit expense' : 'Add expense'}</h2>
        <form onSubmit={handleSubmit} onChange={() => setError('')} className="space-y-5">
          <div className="grid grid-cols-2 gap-3">
            <div className="col-span-2">
              <label htmlFor="expense-description" className={labelStyle}>What was it for?</label>
              <input
                id="expense-description"
                required
                value={description}
                onChange={(e) => setDescription(e.target.value)}
                placeholder="Dinner at the beach shack"
                className="field-input"
              />
            </div>
            <div>
              <label htmlFor="expense-amount" className={labelStyle}>Total amount</label>
              <input
                id="expense-amount"
                required
                type="number"
                step="0.01"
                min="0.01"
                value={amount}
                onChange={(e) => setAmount(e.target.value)}
                className="field-input font-mono-nums"
              />
            </div>
            <div>
              <label htmlFor="expense-category" className={labelStyle}>Category</label>
              <select
                id="expense-category"
                value={category}
                onChange={(e) => setCategory(e.target.value as ExpenseCategory)}
                className="field-input"
              >
                {CATEGORIES.map((c) => (
                  <option key={c} value={c}>
                    {c}
                  </option>
                ))}
              </select>
            </div>
          </div>

          <fieldset>
            <legend className={`${headingStyle} mb-2`}>Who paid?</legend>
            <div className="flex flex-wrap gap-2">
              <Choice label="Everyone paid their own" active={payer === 'own'} onClick={() => setPayer('own')} />
              {members.map((m) => (
                <Choice
                  key={m.userId}
                  label={m.userId === currentUserId ? `${m.name} (you)` : m.name}
                  active={payer === m.userId}
                  onClick={() => setPayer(m.userId)}
                />
              ))}
              {members.length > 1 && (
                <Choice label="More than one person" active={payer === 'several'} onClick={() => setPayer('several')} />
              )}
            </div>
            <p className="text-xs text-ink-400 mt-2">{describePayer()}</p>

            {payer === 'several' && (
              <div className="space-y-2 mt-2">
                {members.map((m) => (
                  <label key={m.userId} className={rowStyle}>
                    <span className="text-sm text-ink-700 dark:text-ink-100 flex-1">{m.name} paid</span>
                    <input
                      type="number"
                      step="0.01"
                      min="0"
                      placeholder="0"
                      value={paidValues[m.userId] ?? ''}
                      onChange={(e) => setPaidValues((prev) => ({ ...prev, [m.userId]: e.target.value }))}
                      className={amountInputStyle}
                    />
                  </label>
                ))}
                {paidProblem && paidCents > 0 && <Problem {...paidProblem} />}
              </div>
            )}
          </fieldset>

          <fieldset>
            <legend className={headingStyle}>How is it shared?</legend>
            <div className="flex items-start justify-between gap-3 mt-1">
              <p className="text-sm text-ink-600 dark:text-ink-100">{describeSplit()}</p>
              {!splitProblem && (
                <button
                  type="button"
                  aria-expanded={showSplit}
                  onClick={() => setSplitOpen(!splitOpen)}
                  className="shrink-0 text-sm font-semibold text-moss-600 dark:text-moss-400 hover:underline"
                >
                  {showSplit ? 'Hide' : 'Change'}
                </button>
              )}
            </div>

            {showSplit && (
              <div className="mt-3 space-y-2">
                <div className="flex flex-wrap gap-2">
                  {SPLIT_OPTIONS.map(({ type, label }) => (
                    <Choice
                      key={type}
                      label={label}
                      active={splitType === type}
                      onClick={() => {
                        setSplitType(type);
                        setSplitOpen(true);
                      }}
                    />
                  ))}
                </div>
                <p className="text-xs text-ink-400">Untick anyone who wasn't part of this expense.</p>
                {members.map((m) => {
                  const isIncluded = includedIds.has(m.userId);
                  return (
                    <div key={m.userId} className={rowStyle}>
                      <label className="flex flex-1 items-center gap-3 text-sm text-ink-700 dark:text-ink-100">
                        <input
                          type="checkbox"
                          checked={isIncluded}
                          onChange={() => {
                            const next = new Set(includedIds);
                            if (isIncluded) next.delete(m.userId);
                            else next.add(m.userId);
                            setIncludedIds(next);
                            setSplitOpen(true);
                          }}
                          className="rounded accent-moss-600"
                        />
                        {m.name}
                      </label>
                      {isIncluded && splitType !== 'Equal' && (
                        <input
                          type="number"
                          step="0.01"
                          min="0"
                          aria-label={splitType === 'Exact' ? `${m.name} should pay` : `${m.name}'s percentage`}
                          placeholder={splitType === 'Exact' ? '0' : '%'}
                          value={splitValues[m.userId] ?? ''}
                          onChange={(e) => setSplitValues((prev) => ({ ...prev, [m.userId]: e.target.value }))}
                          className={amountInputStyle}
                        />
                      )}
                    </div>
                  );
                })}
                {splitProblem && <Problem {...splitProblem} />}
                {maybePaid && <Problem {...maybePaid} isHint />}
              </div>
            )}
          </fieldset>

          {totalCents > 0 && !paidProblem && !splitProblem && (
            <ExpenseResult
              rows={members.map((m) => ({
                userId: m.userId,
                name: m.name,
                paid: getPaid(m.userId),
                share: shareByUser.get(m.userId) ?? 0,
              }))}
            />
          )}

          {error && <p role="alert" className="text-sm text-rust-600 dark:text-rust-400 bg-rust-500/10 rounded-md px-3 py-2">{error}</p>}

          <div className="flex justify-end gap-2">
            <button
              type="button"
              onClick={onClose}
              className="px-4 py-2 text-sm rounded-md font-medium text-ink-600 dark:text-ink-100 hover:bg-paper-200 dark:hover:bg-ink-900 transition-colors"
            >
              Cancel
            </button>
            <button type="submit" disabled={loading} className="btn-primary px-4 py-2">
              {loading ? 'Saving…' : expense ? 'Save changes' : 'Add expense'}
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}
