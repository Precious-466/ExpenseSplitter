import { useState, type FormEvent } from 'react';
import { groupsApi } from '../api/endpoints';
import type { GroupMember } from '../types';
import MemberPicker from './MemberPicker';

interface Props {
  onClose: () => void;
  onCreated: (groupId: number) => void;
}

export default function CreateGroupModal({ onClose, onCreated }: Props) {
  const [name, setName] = useState('');
  const [description, setDescription] = useState('');
  const [people, setPeople] = useState<GroupMember[]>([]);
  const [query, setQuery] = useState('');
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(false);

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setError('');
    if (query.trim()) {
      setError(`Click a person to add "${query.trim()}", or clear the search box.`);
      return;
    }
    setLoading(true);
    try {
      const group = await groupsApi.create(name, description, people.map((p) => p.email));
      onCreated(group.id);
    } catch (err: any) {
      // Some API errors are plain text, others are objects that React can't display.
      const message = err?.response?.data;
      setError(typeof message === 'string' && message ? message : 'Could not create group. Please try again.');
    } finally {
      setLoading(false);
    }
  };

  return (
    <div className="fixed inset-0 bg-ink-950/50 backdrop-blur-sm flex items-center justify-center px-4 z-50">
      <div className="w-full max-w-md paper-card p-6 pt-7">
        <h2 className="font-display text-lg font-semibold text-ink-900 dark:text-paper-100 mb-4">New group</h2>
        <form onSubmit={handleSubmit} className="space-y-4">
          <div>
            <label className="block text-sm font-medium text-ink-600 dark:text-ink-100 mb-1">Group name</label>
            <input
              required
              value={name}
              onChange={(e) => setName(e.target.value)}
              placeholder="Trip to Goa"
              className="field-input"
            />
          </div>
          <div>
            <label className="block text-sm font-medium text-ink-600 dark:text-ink-100 mb-1">Description (optional)</label>
            <input value={description} onChange={(e) => setDescription(e.target.value)} className="field-input" />
          </div>
          <div>
            <MemberPicker selected={people} onChange={setPeople} query={query} onQueryChange={setQuery} />
            <p className="text-xs text-ink-400 mt-1">You can also add people later.</p>
          </div>
          {error && <p role="alert" className="text-sm text-rust-600 dark:text-rust-400 bg-rust-500/10 rounded-md px-3 py-2">{error}</p>}
          <div className="flex justify-end gap-2 pt-2">
            <button
              type="button"
              onClick={onClose}
              className="px-4 py-2 text-sm rounded-md font-medium text-ink-600 dark:text-ink-100 hover:bg-paper-200 dark:hover:bg-ink-900 transition-colors"
            >
              Cancel
            </button>
            <button type="submit" disabled={loading} className="btn-primary px-4 py-2">
              {loading ? 'Creating…' : 'Create group'}
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}
