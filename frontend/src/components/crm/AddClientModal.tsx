import React, { useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { X, Plus } from 'lucide-react';
import api from '../../lib/axios';
import { apiError, stageLabels } from '../../lib/discovery';

interface AddClientModalProps {
  open: boolean;
  onClose: () => void;
  defaultStatus?: number;
}

const inputCls = 'w-full rounded-xl border border-border bg-background px-3 py-2 text-sm text-foreground focus:outline-none focus:ring-2 focus:ring-primary';

const AddClientModal: React.FC<AddClientModalProps> = ({ open, onClose, defaultStatus = 0 }) => {
  const queryClient = useQueryClient();
  const [name, setName] = useState('');
  const [category, setCategory] = useState('');
  const [phone, setPhone] = useState('');
  const [email, setEmail] = useState('');
  const [website, setWebsite] = useState('');
  const [city, setCity] = useState('');
  const [address, setAddress] = useState('');
  const [status, setStatus] = useState<number>(defaultStatus);
  const [reminderDate, setReminderDate] = useState('');
  const [tags, setTags] = useState('');
  const [notes, setNotes] = useState('');

  const createMutation = useMutation({
    mutationFn: async () => {
      return await api.post('/api/lead/manual', {
        name,
        category: category || null,
        phone: phone || null,
        email: email || null,
        website: website || null,
        city: city || null,
        address: address || null,
        status,
        reminderDate: reminderDate ? new Date(reminderDate).toISOString() : null,
        tags: tags || null,
        notes: notes || null,
      });
    },
    onSuccess: () => {
      for (const key of ['leads', 'workspace', 'prospects', 'dashboard-summary']) {
        queryClient.invalidateQueries({ queryKey: [key] });
      }
      setName('');
      setCategory('');
      setPhone('');
      setEmail('');
      setWebsite('');
      setCity('');
      setAddress('');
      setStatus(defaultStatus);
      setReminderDate('');
      setTags('');
      setNotes('');
      onClose();
    },
  });

  if (!open) return null;

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/60 backdrop-blur-sm p-4">
      <div className="w-full max-w-xl max-h-[90vh] overflow-y-auto rounded-2xl border border-border bg-card text-card-foreground shadow-xl">
        <div className="flex items-center justify-between border-b border-border px-6 py-4">
          <div>
            <h3 className="text-lg font-bold">Add Client / Lead</h3>
            <p className="text-xs text-muted-foreground">Add a new client directly to your active company CRM.</p>
          </div>
          <button
            type="button"
            onClick={onClose}
            className="rounded-lg p-1.5 text-muted-foreground hover:bg-secondary hover:text-foreground"
            aria-label="Close modal"
          >
            <X className="h-5 w-5" />
          </button>
        </div>

        <form
          onSubmit={(e) => {
            e.preventDefault();
            createMutation.mutate();
          }}
          className="p-6 space-y-4"
        >
          {createMutation.isError && (
            <p role="alert" className="rounded-xl border border-destructive/30 bg-destructive/10 p-3 text-sm text-destructive">
              {apiError(createMutation.error)}
            </p>
          )}

          <div className="grid gap-4 sm:grid-cols-2">
            <label className="text-sm space-y-1 sm:col-span-2">
              <span className="font-medium">Client / Business Name *</span>
              <input className={inputCls} value={name} onChange={(e) => setName(e.target.value)} required minLength={2} placeholder="e.g. Malabar Traders" />
            </label>

            <label className="text-sm space-y-1">
              <span className="font-medium">Category / Industry</span>
              <input className={inputCls} value={category} onChange={(e) => setCategory(e.target.value)} placeholder="e.g. Retail, Clinic, Agency" />
            </label>

            <label className="text-sm space-y-1">
              <span className="font-medium">Pipeline Stage</span>
              <select className={inputCls} value={status} onChange={(e) => setStatus(Number(e.target.value))}>
                {stageLabels.map((label, idx) => (
                  <option key={label} value={idx}>{label}</option>
                ))}
              </select>
            </label>

            <label className="text-sm space-y-1">
              <span className="font-medium">Phone</span>
              <input className={inputCls} value={phone} onChange={(e) => setPhone(e.target.value)} placeholder="+91 ..." />
            </label>

            <label className="text-sm space-y-1">
              <span className="font-medium">Email</span>
              <input type="email" className={inputCls} value={email} onChange={(e) => setEmail(e.target.value)} placeholder="contact@client.com" />
            </label>

            <label className="text-sm space-y-1">
              <span className="font-medium">Website</span>
              <input className={inputCls} value={website} onChange={(e) => setWebsite(e.target.value)} placeholder="https://..." />
            </label>

            <label className="text-sm space-y-1">
              <span className="font-medium">City</span>
              <input className={inputCls} value={city} onChange={(e) => setCity(e.target.value)} placeholder="e.g. Kochi" />
            </label>

            <label className="text-sm space-y-1 sm:col-span-2">
              <span className="font-medium">Address</span>
              <input className={inputCls} value={address} onChange={(e) => setAddress(e.target.value)} placeholder="Street, area, landmark" />
            </label>

            <label className="text-sm space-y-1">
              <span className="font-medium">Follow-up Reminder</span>
              <input type="datetime-local" className={inputCls} value={reminderDate} onChange={(e) => setReminderDate(e.target.value)} />
            </label>

            <label className="text-sm space-y-1">
              <span className="font-medium">Tags</span>
              <input className={inputCls} value={tags} onChange={(e) => setTags(e.target.value)} placeholder="website;whatsapp;priority" />
            </label>

            <label className="text-sm space-y-1 sm:col-span-2">
              <span className="font-medium">Notes</span>
              <textarea rows={3} className={inputCls} value={notes} onChange={(e) => setNotes(e.target.value)} placeholder="Initial requirement, budget, or call summary..." />
            </label>
          </div>

          <div className="flex justify-end gap-3 border-t border-border pt-4">
            <button type="button" onClick={onClose} className="rounded-xl border border-border px-4 py-2 text-sm font-medium hover:bg-secondary">
              Cancel
            </button>
            <button
              type="submit"
              disabled={createMutation.isPending}
              className="inline-flex items-center gap-1.5 rounded-xl bg-primary px-4 py-2 text-sm font-semibold text-primary-foreground hover:opacity-95 disabled:opacity-50"
            >
              <Plus className="h-4 w-4" />
              <span>{createMutation.isPending ? 'Saving...' : 'Save Client'}</span>
            </button>
          </div>
        </form>
      </div>
    </div>
  );
};

export default AddClientModal;
