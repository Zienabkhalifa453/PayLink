import { useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Building2, Pencil, Plus, Trash2 } from 'lucide-react';
import { toast } from 'sonner';
import { CategoryIcon, toastError } from '../../components/payment-bits';
import { ReasonDialog } from '../../components/ReasonDialog';
import {
  Alert,
  Badge,
  Button,
  Card,
  Dialog,
  EmptyState,
  Input,
  PageHeader,
  Select,
  Skeleton,
  Toggle,
} from '../../components/ui';
import { api, type FieldDefinition, type ServiceDefinition } from '../../lib/api';
import { formatAmount } from '../../lib/format';
import { useBillers } from '../../lib/queries';
import { useSession } from '../../lib/session';
import { billerCategories, type AmountEntry, type BillerCategory, type BillerView, type ServiceView } from '../../lib/types';

export function CatalogPage() {
  const session = useSession();
  const admin = session?.role === 'ADMIN';
  const billers = useBillers(true);
  const [adding, setAdding] = useState(false);

  return (
    <>
      <PageHeader
        title="Biller catalog"
        description={admin ? 'Add billers and services, change ranges, switch billers on and off. Every change is audited.' : 'Read-only for support.'}
        actions={
          admin && (
            <Button icon={<Plus className="size-4" />} onClick={() => setAdding(true)}>
              Add biller
            </Button>
          )
        }
      />

      {billers.isLoading && (
        <div className="space-y-4">
          {[0, 1, 2].map((i) => (
            <Skeleton key={i} className="h-40 rounded-2xl" />
          ))}
        </div>
      )}

      {billers.data?.length === 0 && (
        <Card>
          <EmptyState icon={<Building2 className="size-6" />} title="No billers yet" />
        </Card>
      )}

      <div className="space-y-5">
        {billers.data?.map((biller) => <BillerCard key={biller.id} biller={biller} admin={admin} />)}
      </div>

      {admin && <AddBillerDialog open={adding} onClose={() => setAdding(false)} />}
    </>
  );
}

function useRefreshCatalog() {
  const queryClient = useQueryClient();
  return () => {
    void queryClient.invalidateQueries({ queryKey: ['billers'] });
    void queryClient.invalidateQueries({ queryKey: ['audit'] });
  };
}

function BillerCard({ biller, admin }: { biller: BillerView; admin: boolean }) {
  const refresh = useRefreshCatalog();
  const [switching, setSwitching] = useState(false);
  const [renaming, setRenaming] = useState(false);
  const [addingService, setAddingService] = useState(false);
  const [editing, setEditing] = useState<ServiceView | null>(null);
  const [name, setName] = useState(biller.name);

  const update = useMutation({
    mutationFn: (body: { name?: string; enabled?: boolean; reason?: string }) => api.updateBiller(biller.code, body),
    onSuccess: (_, body) => {
      toast.success(body.enabled === undefined ? 'Biller renamed' : body.enabled ? `${biller.name} enabled` : `${biller.name} disabled`);
      setSwitching(false);
      setRenaming(false);
      refresh();
    },
    onError: toastError,
  });

  return (
    <Card className={biller.enabled ? undefined : 'opacity-80'}>
      <div className="flex flex-wrap items-center gap-4 border-b border-zinc-100 px-5 py-4 dark:border-zinc-800">
        <CategoryIcon category={biller.category} />
        <div className="min-w-0 flex-1">
          <p className="flex flex-wrap items-center gap-2 font-semibold">
            {biller.name}
            <code className="rounded bg-zinc-100 px-1.5 py-0.5 font-mono text-xs font-normal text-zinc-500 dark:bg-zinc-800">
              {biller.code}
            </code>
          </p>
          <p className="text-sm text-zinc-500 dark:text-zinc-400">{biller.category}</p>
        </div>
        <Badge tone={biller.enabled ? 'success' : 'neutral'}>{biller.enabled ? 'Enabled' : 'Disabled'}</Badge>
        {admin && (
          <>
            <Toggle checked={biller.enabled} onChange={() => setSwitching(true)} label={`Enable ${biller.name}`} />
            <Button variant="ghost" size="sm" icon={<Pencil className="size-3.5" />} onClick={() => setRenaming(true)}>
              Rename
            </Button>
            <Button variant="secondary" size="sm" icon={<Plus className="size-3.5" />} onClick={() => setAddingService(true)}>
              Service
            </Button>
          </>
        )}
      </div>

      <div className="scrollbar-thin overflow-x-auto">
        <table className="w-full text-sm">
          <thead>
            <tr className="text-left text-xs font-medium tracking-wide text-zinc-500 uppercase">
              <th className="px-5 py-2.5">Service</th>
              <th className="px-3 py-2.5">Amount</th>
              <th className="px-3 py-2.5">Range (EGP)</th>
              <th className="px-3 py-2.5">Input fields</th>
              <th className="px-5 py-2.5 text-right">Status</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-zinc-100 dark:divide-zinc-800">
            {biller.services.map((service) => (
              <tr key={service.id}>
                <td className="px-5 py-3">
                  <p className="font-medium">{service.name}</p>
                  <p className="font-mono text-xs text-zinc-400">{service.id}</p>
                </td>
                <td className="px-3 py-3">
                  <Badge tone={service.amountEntry === 'BillerSetsAmount' ? 'info' : 'brand'}>
                    {service.amountEntry === 'BillerSetsAmount' ? 'From biller' : 'Customer enters'}
                  </Badge>
                </td>
                <td className="tabular px-3 py-3 whitespace-nowrap">
                  {formatAmount(service.minAmount)} – {formatAmount(service.maxAmount)}
                </td>
                <td className="px-3 py-3">
                  <div className="flex flex-wrap gap-1.5">
                    {service.fields.map((field) => (
                      <span
                        key={field.key}
                        title={field.pattern}
                        className="rounded-md bg-zinc-100 px-2 py-0.5 font-mono text-xs text-zinc-600 dark:bg-zinc-800 dark:text-zinc-300"
                      >
                        {field.key} <span className="text-zinc-400">{field.pattern}</span>
                      </span>
                    ))}
                  </div>
                </td>
                <td className="px-5 py-3 text-right whitespace-nowrap">
                  <Badge tone={service.enabled ? 'success' : 'neutral'}>{service.enabled ? 'On' : 'Off'}</Badge>
                  {admin && (
                    <Button
                      variant="ghost"
                      size="sm"
                      className="ml-2"
                      aria-label={`Edit ${service.name}`}
                      icon={<Pencil className="size-3.5" />}
                      onClick={() => setEditing(service)}
                    />
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <ReasonDialog
        open={switching}
        optional
        title={biller.enabled ? `Disable ${biller.name}?` : `Enable ${biller.name}?`}
        description={
          biller.enabled
            ? 'Customers stop seeing it. Quotes made before are refused with BILLER_DISABLED.'
            : 'Only billers PayLink has an integration for can be enabled (otherwise BILLER_INTEGRATION_MISSING).'
        }
        confirmLabel={biller.enabled ? 'Disable' : 'Enable'}
        danger={biller.enabled}
        loading={update.isPending}
        onClose={() => setSwitching(false)}
        onConfirm={(reason) => update.mutate({ enabled: !biller.enabled, reason: reason || undefined })}
      />

      <ReasonDialog
        open={renaming}
        optional
        title={`Rename ${biller.code}`}
        confirmLabel="Save"
        loading={update.isPending}
        onClose={() => setRenaming(false)}
        onConfirm={(reason) => update.mutate({ name: name.trim(), reason: reason || undefined })}
      >
        <Input label="Name" value={name} onChange={(event) => setName(event.target.value)} />
      </ReasonDialog>

      {editing && <EditServiceDialog service={editing} onClose={() => setEditing(null)} />}
      {addingService && <AddServiceDialog biller={biller} onClose={() => setAddingService(false)} />}
    </Card>
  );
}

function EditServiceDialog({ service, onClose }: { service: ServiceView; onClose: () => void }) {
  const refresh = useRefreshCatalog();
  const [name, setName] = useState(service.name);
  const [min, setMin] = useState(String(service.minAmount));
  const [max, setMax] = useState(String(service.maxAmount));
  const [enabled, setEnabled] = useState(service.enabled);

  const update = useMutation({
    mutationFn: (reason: string) =>
      api.updateService(service.id, {
        name: name.trim() !== service.name ? name.trim() : undefined,
        minAmount: Number(min) !== service.minAmount ? Number(min) : undefined,
        maxAmount: Number(max) !== service.maxAmount ? Number(max) : undefined,
        enabled: enabled !== service.enabled ? enabled : undefined,
        reason: reason || undefined,
      }),
    onSuccess: () => {
      toast.success('Service updated', { description: 'New ranges apply to new quotes only.' });
      refresh();
      onClose();
    },
    onError: toastError,
  });

  return (
    <ReasonDialog
      open
      optional
      title={`Edit ${service.name}`}
      description="A range must stay inside the global payment range (RANGE_OUTSIDE_GLOBAL)."
      confirmLabel="Save"
      loading={update.isPending}
      onClose={onClose}
      onConfirm={(reason) => update.mutate(reason)}
    >
      <Input label="Name" value={name} onChange={(event) => setName(event.target.value)} />
      <div className="grid grid-cols-2 gap-3">
        <Input label="Min" type="number" step="0.01" value={min} onChange={(event) => setMin(event.target.value)} />
        <Input label="Max" type="number" step="0.01" value={max} onChange={(event) => setMax(event.target.value)} />
      </div>
      <label className="flex items-center justify-between rounded-xl bg-zinc-50 px-4 py-3 text-sm dark:bg-zinc-800/50">
        Customers can use this service
        <Toggle checked={enabled} onChange={setEnabled} label="Enabled" />
      </label>
    </ReasonDialog>
  );
}

// --- Adding -----------------------------------------------------------------------------------

const emptyService = (): ServiceDefinition => ({
  name: '',
  amountEntry: 'BillerSetsAmount',
  minAmount: 5,
  maxAmount: 10000,
  fields: [{ key: 'accountNumber', label: 'Account number', pattern: '^[0-9]{10}$' }],
});

function ServiceEditor({ value, onChange }: { value: ServiceDefinition; onChange: (value: ServiceDefinition) => void }) {
  const setField = (index: number, patch: Partial<FieldDefinition>) =>
    onChange({ ...value, fields: value.fields.map((field, i) => (i === index ? { ...field, ...patch } : field)) });

  return (
    <div className="space-y-3">
      <div className="grid gap-3 sm:grid-cols-2">
        <Input label="Service name" placeholder="Internet bill" value={value.name} onChange={(e) => onChange({ ...value, name: e.target.value })} />
        <Select
          label="Who sets the amount"
          value={value.amountEntry}
          onChange={(e) => onChange({ ...value, amountEntry: e.target.value as AmountEntry })}
        >
          <option value="BillerSetsAmount">The biller (bill inquiry)</option>
          <option value="CustomerEntersAmount">The customer types it</option>
        </Select>
        <Input
          label="Min amount"
          type="number"
          step="0.01"
          value={value.minAmount}
          onChange={(e) => onChange({ ...value, minAmount: Number(e.target.value) })}
        />
        <Input
          label="Max amount"
          type="number"
          step="0.01"
          value={value.maxAmount}
          onChange={(e) => onChange({ ...value, maxAmount: Number(e.target.value) })}
        />
      </div>
      <div>
        <p className="mb-2 text-sm font-medium text-zinc-700 dark:text-zinc-300">Input fields</p>
        <div className="space-y-2">
          {value.fields.map((field, index) => (
            <div key={index} className="grid grid-cols-[1fr_1fr_1.2fr_auto] gap-2">
              <Input placeholder="key" value={field.key} onChange={(e) => setField(index, { key: e.target.value })} />
              <Input placeholder="Label" value={field.label} onChange={(e) => setField(index, { label: e.target.value })} />
              <Input
                placeholder="^[0-9]{10}$"
                value={field.pattern}
                onChange={(e) => setField(index, { pattern: e.target.value })}
                className="[&_input]:font-mono"
              />
              <Button
                variant="ghost"
                aria-label="Remove field"
                disabled={value.fields.length === 1}
                icon={<Trash2 className="size-4" />}
                onClick={() => onChange({ ...value, fields: value.fields.filter((_, i) => i !== index) })}
              />
            </div>
          ))}
        </div>
        <Button
          variant="ghost"
          size="sm"
          className="mt-2"
          icon={<Plus className="size-3.5" />}
          onClick={() => onChange({ ...value, fields: [...value.fields, { key: '', label: '', pattern: '' }] })}
        >
          Add field
        </Button>
      </div>
    </div>
  );
}

function AddBillerDialog({ open, onClose }: { open: boolean; onClose: () => void }) {
  const refresh = useRefreshCatalog();
  const [code, setCode] = useState('');
  const [name, setName] = useState('');
  const [category, setCategory] = useState<BillerCategory>('Internet');
  const [enabled, setEnabled] = useState(false);
  const [reason, setReason] = useState('');
  const [service, setService] = useState(emptyService);

  const add = useMutation({
    mutationFn: () =>
      api.addBiller({
        code: code.trim(),
        name: name.trim(),
        category,
        enabled,
        reason: reason.trim() || undefined,
        services: [service],
      }),
    onSuccess: (biller) => {
      toast.success(`${biller.name} added`);
      refresh();
      setCode('');
      setName('');
      setService(emptyService());
      onClose();
    },
    onError: toastError,
  });

  return (
    <Dialog
      open={open}
      onClose={onClose}
      wide
      title="Add a biller"
      description="With its first service. You can add more services later."
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button loading={add.isPending} onClick={() => add.mutate()}>
            Add biller
          </Button>
        </>
      }
    >
      <div className="space-y-4 pb-2">
        <div className="grid gap-3 sm:grid-cols-3">
          <Input label="Code" placeholder="NETLINK" value={code} onChange={(e) => setCode(e.target.value.toUpperCase())} />
          <Input label="Name" placeholder="NetLink" value={name} onChange={(e) => setName(e.target.value)} />
          <Select label="Category" value={category} onChange={(e) => setCategory(e.target.value as BillerCategory)}>
            {billerCategories.map((c) => (
              <option key={c}>{c}</option>
            ))}
          </Select>
        </div>
        <div className="rounded-xl border border-zinc-200 p-4 dark:border-zinc-800">
          <ServiceEditor value={service} onChange={setService} />
        </div>
        <label className="flex items-center justify-between rounded-xl bg-zinc-50 px-4 py-3 text-sm dark:bg-zinc-800/50">
          <span>
            Enable now
            <span className="block text-xs text-zinc-500">
              Needs an integration; ElectroCo, AquaCo and TopUpNet have one.
            </span>
          </span>
          <Toggle checked={enabled} onChange={setEnabled} label="Enable now" />
        </label>
        <Input label="Reason (optional)" value={reason} onChange={(e) => setReason(e.target.value)} />
        {enabled && (
          <Alert tone="warning">A new code has no adapter, so the API will answer BILLER_INTEGRATION_MISSING.</Alert>
        )}
      </div>
    </Dialog>
  );
}

function AddServiceDialog({ biller, onClose }: { biller: BillerView; onClose: () => void }) {
  const refresh = useRefreshCatalog();
  const [service, setService] = useState(emptyService);

  const add = useMutation({
    mutationFn: () => api.addService(biller.code, service),
    onSuccess: (created) => {
      toast.success(`${created.name} added to ${biller.name}`);
      refresh();
      onClose();
    },
    onError: toastError,
  });

  return (
    <Dialog
      open
      wide
      onClose={onClose}
      title={`Add a service to ${biller.name}`}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button loading={add.isPending} onClick={() => add.mutate()}>
            Add service
          </Button>
        </>
      }
    >
      <div className="pb-2">
        <ServiceEditor value={service} onChange={setService} />
      </div>
    </Dialog>
  );
}
