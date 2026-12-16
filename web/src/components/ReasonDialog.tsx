import { useState, type ReactNode } from 'react';
import { Button, Dialog, Input } from './ui';

interface ReasonDialogProps {
  open: boolean;
  title: ReactNode;
  description?: ReactNode;
  confirmLabel: string;
  danger?: boolean;
  optional?: boolean;
  loading?: boolean;
  onClose: () => void;
  onConfirm: (reason: string) => void;
  children?: ReactNode;
}

/** Asks why before a staff action: the reason is stored in the audit record (D-22). */
export function ReasonDialog(props: ReasonDialogProps) {
  // Mounted only while open, so every opening starts with an empty reason.
  return props.open ? <ReasonDialogBody {...props} /> : null;
}

function ReasonDialogBody({
  title,
  description,
  confirmLabel,
  danger,
  optional,
  loading,
  onClose,
  onConfirm,
  children,
}: ReasonDialogProps) {
  const [reason, setReason] = useState('');

  return (
    <Dialog
      open
      onClose={onClose}
      title={title}
      description={description}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button
            variant={danger ? 'danger' : 'primary'}
            loading={loading}
            disabled={!optional && !reason.trim()}
            onClick={() => onConfirm(reason.trim())}
          >
            {confirmLabel}
          </Button>
        </>
      }
    >
      <div className="space-y-4 pb-2">
        {children}
        <Input
          label={optional ? 'Reason (optional)' : 'Reason'}
          placeholder="Kept in the audit trail"
          value={reason}
          onChange={(event) => setReason(event.target.value)}
        />
      </div>
    </Dialog>
  );
}
