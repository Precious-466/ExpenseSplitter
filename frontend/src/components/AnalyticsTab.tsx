import { Bar, BarChart, CartesianGrid, Cell, Legend, Pie, PieChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import type { ReactNode } from 'react';
import type { Expense, GroupMember } from '../types';

interface Props {
  expenses: Expense[];
  members: GroupMember[];
}

interface Person {
  key: string;
  name: string;
  color: string;
  paid: number; // money they actually handed over
  share: number; // what they should pay
}

type ChartRow = { label: string; [personKey: string]: string | number };

const MAX_COLORS = 8;
const money = (value: unknown) => `$${Number(value).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;
const compact = (value: number) => value.toLocaleString(undefined, { notation: value >= 10000 ? 'compact' : 'standard' });

// Who actually handed over money for an expense, and how much.
function getPayments(e: Expense): { userId: number; amount: number }[] {
  if (e.payments.length > 0) return e.payments;
  if (e.paidByUserId !== null) return [{ userId: e.paidByUserId, amount: e.amount }];
  return e.shares.map((s) => ({ userId: s.userId, amount: s.amountOwed })); // everyone paid their own
}

function getPeople(expenses: Expense[], members: GroupMember[]): Person[] {
  const people = members.map((m, i) => {
    let paid = 0;
    let share = 0;
    for (const e of expenses) {
      paid += getPayments(e).find((p) => p.userId === m.userId)?.amount ?? 0;
      share += e.shares.find((s) => s.userId === m.userId)?.amountOwed ?? 0;
    }
    return { key: `u${m.userId}`, name: m.name, color: `var(--chart-${i + 1})`, paid, share };
  });
  if (people.length <= MAX_COLORS) return people;

  // More people than distinct colours: keep the people who paid most and group the rest.
  const ranked = [...people].sort((a, b) => b.paid - a.paid);
  const top = ranked.slice(0, MAX_COLORS - 1).map((p, i) => ({ ...p, color: `var(--chart-${i + 1})` }));
  const rest = ranked.slice(MAX_COLORS - 1);
  const sum = (field: 'paid' | 'share') => rest.reduce((total, p) => total + p[field], 0);
  return [
    ...top,
    { key: 'others', name: `${rest.length} others`, color: `var(--chart-${MAX_COLORS})`, paid: sum('paid'), share: sum('share') },
  ];
}

function groupByPerson(expenses: Expense[], people: Person[], getLabel: (e: Expense) => string): ChartRow[] {
  const keys = new Set(people.map((p) => p.key));
  const rows = new Map<string, ChartRow>();
  for (const e of expenses) {
    const label = getLabel(e);
    const row = rows.get(label) ?? { label };
    for (const p of getPayments(e)) {
      const key = keys.has(`u${p.userId}`) ? `u${p.userId}` : 'others';
      row[key] = Number(row[key] ?? 0) + p.amount;
    }
    rows.set(label, row);
  }
  return [...rows.values()];
}

function ChartCard({ title, note, children }: { title: string; note: string; children: ReactNode }) {
  return (
    <section className="paper-card p-5 pt-6 min-w-0">
      <h3 className="text-sm font-semibold text-ink-900 dark:text-paper-100">{title}</h3>
      <p className="text-xs text-ink-400 mb-4">{note}</p>
      {children}
    </section>
  );
}

const tooltipStyle = {
  contentStyle: { background: 'var(--chart-surface)', border: '1px solid var(--chart-grid)', borderRadius: 6, fontSize: 12 },
  itemStyle: { color: 'var(--chart-text)' },
  labelStyle: { color: 'var(--chart-text)', fontWeight: 600 },
  cursor: { fill: 'var(--chart-grid)', opacity: 0.35 },
};
const axis = { fontSize: 12, tickLine: false, stroke: 'var(--chart-grid)', tick: { fill: 'var(--chart-text)' } };
const legend = <Legend itemSorter={null} iconType="circle" iconSize={9} formatter={(name) => <span style={{ color: 'var(--chart-text)', fontSize: 12 }}>{name}</span>} />;

function StackedByPerson({ rows, people }: { rows: ChartRow[]; people: Person[] }) {
  return (
    <ResponsiveContainer width="100%" height={260}>
      <BarChart data={rows}>
        <CartesianGrid vertical={false} stroke="var(--chart-grid)" />
        <XAxis dataKey="label" {...axis} />
        <YAxis {...axis} width={48} axisLine={false} tickFormatter={compact} />
        <Tooltip {...tooltipStyle} formatter={money} />
        {legend}
        {people.map((p) => (
          <Bar key={p.key} dataKey={p.key} name={p.name} stackId="people" fill={p.color} stroke="var(--chart-surface)" strokeWidth={2} maxBarSize={28} isAnimationActive={false} />
        ))}
      </BarChart>
    </ResponsiveContainer>
  );
}

export default function AnalyticsTab({ expenses, members }: Props) {
  if (expenses.length === 0) return <p className="text-sm text-ink-400">No data yet. Add an expense to see the charts.</p>;

  const people = getPeople(expenses, members);
  const payers = people.filter((p) => p.paid > 0);
  const total = expenses.reduce((sum, e) => sum + e.amount, 0);

  const oldestFirst = [...expenses].sort((a, b) => a.incurredAt.localeCompare(b.incurredAt));
  const monthOf = (e: Expense) => new Date(e.incurredAt).toLocaleDateString(undefined, { month: 'short', year: 'numeric' });
  const dayOf = (e: Expense) => new Date(e.incurredAt).toLocaleDateString(undefined, { day: 'numeric', month: 'short' });
  const severalMonths = new Set(oldestFirst.map(monthOf)).size > 1;

  return (
    <div className="space-y-6">
      <div className="grid md:grid-cols-2 gap-6">
        <ChartCard title="Who paid how much" note="Money each person actually paid">
          <div className="flex flex-wrap items-center gap-4">
            <div className="flex-1 min-w-[170px]">
              <ResponsiveContainer width="100%" height={220}>
                <PieChart>
                  <Pie data={payers} dataKey="paid" nameKey="name" outerRadius="95%" isAnimationActive={false} stroke="var(--chart-surface)" strokeWidth={2}>
                    {payers.map((p) => (
                      <Cell key={p.key} fill={p.color} />
                    ))}
                  </Pie>
                  <Tooltip {...tooltipStyle} formatter={money} />
                </PieChart>
              </ResponsiveContainer>
            </div>
            <ul className="flex-1 min-w-[150px] space-y-2">
              {payers.map((p) => (
                <li key={p.key} className="flex items-start gap-2 text-sm text-ink-900 dark:text-paper-100">
                  <span className="mt-1.5 h-2.5 w-2.5 rounded-full shrink-0" style={{ background: p.color }} />
                  <span className="min-w-0">
                    <span className="block font-medium break-words">{p.name}</span>
                    <span className="block text-xs text-ink-400 font-mono-nums">
                      {money(p.paid)} · {((p.paid / total) * 100).toFixed(1)}%
                    </span>
                  </span>
                </li>
              ))}
            </ul>
          </div>
        </ChartCard>

        <ChartCard title="Paid vs. should pay" note="Paid more than they should? They get money back. Settlements not included">
          <ResponsiveContainer width="100%" height={260}>
            <BarChart data={people} barGap={2}>
              <CartesianGrid vertical={false} stroke="var(--chart-grid)" />
              <XAxis dataKey="name" {...axis} />
              <YAxis {...axis} width={48} axisLine={false} tickFormatter={compact} />
              <Tooltip {...tooltipStyle} formatter={money} />
              {legend}
              <Bar dataKey="paid" name="Paid" fill="var(--chart-paid)" radius={[4, 4, 0, 0]} maxBarSize={24} isAnimationActive={false} />
              <Bar dataKey="share" name="Should pay" fill="var(--chart-share)" radius={[4, 4, 0, 0]} maxBarSize={24} isAnimationActive={false} />
            </BarChart>
          </ResponsiveContainer>
        </ChartCard>

        <ChartCard title="Spending over time" note={`Money each person paid, by ${severalMonths ? 'month' : 'day'}`}>
          <StackedByPerson rows={groupByPerson(oldestFirst, people, severalMonths ? monthOf : dayOf)} people={payers} />
        </ChartCard>

        <ChartCard title="What the money goes on" note="Money each person paid, by category">
          <StackedByPerson rows={groupByPerson(expenses, people, (e) => e.category)} people={payers} />
        </ChartCard>
      </div>

      <section className="paper-card p-5 pt-6 overflow-x-auto">
        <h3 className="text-sm font-semibold text-ink-900 dark:text-paper-100 mb-3">Totals</h3>
        <table className="w-full text-sm text-ink-900 dark:text-paper-100">
          <thead className="text-xs text-ink-400">
            <tr>
              <th className="text-left font-medium pb-2">Person</th>
              <th className="text-right font-medium pb-2 pl-4">Paid</th>
              <th className="text-right font-medium pb-2 pl-4">Should pay</th>
            </tr>
          </thead>
          <tbody className="font-mono-nums">
            {people.map((p) => (
              <tr key={p.key} className="border-t border-paper-300 dark:border-ink-600">
                <td className="py-2 font-sans">{p.name}</td>
                <td className="py-2 pl-4 text-right">{money(p.paid)}</td>
                <td className="py-2 pl-4 text-right">{money(p.share)}</td>
              </tr>
            ))}
          </tbody>
          <tfoot className="font-mono-nums font-semibold">
            <tr className="border-t-2 border-paper-300 dark:border-ink-600">
              <td className="pt-2 font-sans">Total spent</td>
              <td className="pt-2 pl-4 text-right">{money(total)}</td>
              <td className="pt-2 pl-4 text-right">{money(total)}</td>
            </tr>
          </tfoot>
        </table>
      </section>
    </div>
  );
}
