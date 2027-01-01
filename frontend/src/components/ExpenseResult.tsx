import { formatCents } from '../utils/split';

interface Row {
  userId: number;
  name: string;
  paid: number;
  share: number;
}

/** Shows the maths: what each person paid, what they should pay, and the difference. */
export default function ExpenseResult({ rows }: { rows: Row[] }) {
  const settled = rows.every((r) => r.paid === r.share);

  return (
    <section aria-label="Result" className="rounded-md border border-paper-300 dark:border-ink-600 px-3 py-3">
      <h3 className="text-sm font-semibold text-ink-900 dark:text-paper-100">
        {settled ? 'No one owes anything' : 'Who owes what'}
      </h3>
      <table className="w-full text-xs sm:text-sm text-ink-900 dark:text-paper-100">
        <thead className="text-xs text-ink-400">
          <tr>
            <th className="text-left font-medium py-1">Person</th>
            <th className="text-right font-medium py-1 pl-2">Paid</th>
            <th className="text-right font-medium py-1 pl-2">Should pay</th>
            <th className="text-right font-medium py-1 pl-2">Result</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((r) => {
            const difference = r.paid - r.share;
            return (
              <tr key={r.userId} className="border-t border-paper-300 dark:border-ink-600">
                <td className="py-1.5 font-medium break-words">{r.name}</td>
                <td className="py-1.5 pl-2 text-right">{formatCents(r.paid)}</td>
                <td className="py-1.5 pl-2 text-right">{formatCents(r.share)}</td>
                <td
                  className={`py-1.5 pl-2 text-right font-semibold ${
                    difference > 0
                      ? 'text-moss-600 dark:text-moss-400'
                      : difference < 0
                      ? 'text-rust-600 dark:text-rust-400'
                      : 'text-ink-400'
                  }`}
                >
                  {difference === 0 ? 'settled' : `${difference > 0 ? 'gets back' : 'owes'} ${formatCents(difference)}`}
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </section>
  );
}
