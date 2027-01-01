import { useState, type FormEvent } from "react";
import { groupsApi } from "../api/endpoints";
import type { GroupMember } from "../types";
import MemberPicker from "./MemberPicker";

interface Props {
  groupId: number;
  members: GroupMember[];
  onClose: () => void;
  onAdded: () => void;
}

export default function AddMemberModal({
  groupId,
  members,
  onClose,
  onAdded,
}: Props) {
  const [people, setPeople] = useState<GroupMember[]>([]);
  const [query, setQuery] = useState("");
  const [addedIds, setAddedIds] = useState<number[]>([]);
  const [error, setError] = useState("");
  const [loading, setLoading] = useState(false);

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setError("");
    if (query.trim()) {
      setError(
        `Click a person to add "${query.trim()}", or clear the search box.`,
      );
      return;
    }
    setLoading(true);
    try {
      for (const person of people) {
        await groupsApi.addMember(groupId, person.email);
        // Drop each person once added, so retrying after an error doesn't add them twice.
        setPeople((prev) => prev.filter((p) => p.userId !== person.userId));
        setAddedIds((prev) => [...prev, person.userId]);
      }
      onAdded();
    } catch (err: any) {
      // Some API errors are plain text, others are objects that React can't display.
      const message = err?.response?.data;
      setError(
        typeof message === "string" && message
          ? message
          : "Could not add member. Please try again.",
      );
    } finally {
      setLoading(false);
    }
  };

  return (
    <div className="fixed inset-0 bg-ink-950/50 backdrop-blur-sm flex items-center justify-center px-4 z-50">
      <div className="w-full max-w-md paper-card p-6 pt-7">
        <h2 className="font-display text-lg font-semibold text-ink-900 dark:text-paper-100 mb-4">
          Add members
        </h2>
        <form onSubmit={handleSubmit} className="space-y-4">
          <MemberPicker
            selected={people}
            onChange={setPeople}
            query={query}
            onQueryChange={setQuery}
            excludeIds={[...members.map((m) => m.userId), ...addedIds]}
          />
          {error && (
            <p
              role="alert"
              className="text-sm text-rust-600 dark:text-rust-400 bg-rust-500/10 rounded-md px-3 py-2"
            >
              {error}
            </p>
          )}
          <div className="flex justify-end gap-2 pt-2">
            <button
              type="button"
              onClick={addedIds.length > 0 ? onAdded : onClose}
              className="px-4 py-2 text-sm rounded-md font-medium text-ink-600 dark:text-ink-100 hover:bg-paper-200 dark:hover:bg-ink-900 transition-colors"
            >
              Cancel
            </button>
            <button
              type="submit"
              disabled={loading || (people.length === 0 && !query.trim())}
              className="btn-primary px-4 py-2"
            >
              {loading ? "Adding…" : "Add to group"}
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}
