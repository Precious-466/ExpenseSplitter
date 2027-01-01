import { useEffect, useState, type KeyboardEvent } from 'react';
import { usersApi } from '../api/endpoints';
import type { GroupMember } from '../types';

interface Props {
  selected: GroupMember[];
  onChange: (selected: GroupMember[]) => void;
  query: string;
  onQueryChange: (query: string) => void;
  excludeIds?: number[];
}

type SearchStatus = 'searching' | 'done' | 'failed';

export default function MemberPicker({ selected, onChange, query, onQueryChange, excludeIds = [] }: Props) {
  const [results, setResults] = useState<GroupMember[]>([]);
  const [status, setStatus] = useState<SearchStatus>('searching');
  const term = query.trim();

  useEffect(() => {
    setResults([]);
    setStatus('searching');
    if (!term) return;

    // Wait for a pause in typing, and ignore replies that arrive after the text has changed.
    let outdated = false;
    const timer = setTimeout(() => {
      usersApi
        .search(term)
        .then((users) => {
          if (outdated) return;
          setResults(users);
          setStatus('done');
        })
        .catch(() => {
          if (!outdated) setStatus('failed');
        });
    }, 250);

    return () => {
      outdated = true;
      clearTimeout(timer);
    };
  }, [term]);

  const hiddenIds = new Set([...excludeIds, ...selected.map((m) => m.userId)]);
  const options = results.filter((u) => !hiddenIds.has(u.userId));

  const add = (person: GroupMember) => {
    onChange([...selected, person]);
    onQueryChange('');
  };

  const handleKeyDown = (e: KeyboardEvent) => {
    if (e.key !== 'Enter' || !term) return;
    e.preventDefault(); // Enter picks a person here instead of submitting the form.
    if (options.length > 0) add(options[0]);
  };

  const emptyMessage = () => {
    if (status === 'searching') return 'Searching…';
    if (status === 'failed') return 'Search failed. Please try again.';
    return results.length > 0 ? 'Already added.' : 'No one found. They need to register first.';
  };

  return (
    <div>
      <label htmlFor="member-search" className="block text-sm font-medium text-ink-600 dark:text-ink-100 mb-1">
        Add people by name or email
      </label>

      {selected.length > 0 && (
        <div className="flex flex-wrap gap-2 mb-2">
          {selected.map((m) => (
            <span
              key={m.userId}
              title={m.email}
              className="inline-flex items-center gap-1.5 text-sm text-moss-700 dark:text-moss-400 bg-moss-500/10 rounded-full pl-3 pr-2 py-1"
            >
              {m.name}
              <button
                type="button"
                aria-label={`Remove ${m.name}`}
                onClick={() => onChange(selected.filter((s) => s.userId !== m.userId))}
                className="px-1 font-semibold hover:text-rust-500"
              >
                ×
              </button>
            </span>
          ))}
        </div>
      )}

      <input
        id="member-search"
        autoComplete="off"
        value={query}
        onChange={(e) => onQueryChange(e.target.value)}
        onKeyDown={handleKeyDown}
        placeholder="Start typing, then click a person"
        className="field-input"
      />

      {term && (
        <div className="mt-1 max-h-48 overflow-y-auto rounded-md border border-paper-300 dark:border-ink-600">
          {options.length > 0 ? (
            options.map((u) => (
              <button
                key={u.userId}
                type="button"
                onClick={() => add(u)}
                className="block w-full text-left px-3 py-2 hover:bg-moss-500/10 transition-colors"
              >
                <span className="block text-sm font-medium text-ink-900 dark:text-paper-100">{u.name}</span>
                <span className="block text-xs text-ink-400">{u.email}</span>
              </button>
            ))
          ) : (
            <p role="status" className="text-sm text-ink-400 px-3 py-2">{emptyMessage()}</p>
          )}
        </div>
      )}
    </div>
  );
}
