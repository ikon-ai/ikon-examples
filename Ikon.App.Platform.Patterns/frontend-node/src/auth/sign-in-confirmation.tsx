import { useState } from 'react';
import { useAuth } from '@ikonai/sdk-react-ui';
import { useI18n } from '../i18n/i18n';

export function SignInConfirmation() {
  const { t } = useI18n();
  const { pendingSignIn, confirmPendingSignIn } = useAuth();
  const [answering, setAnswering] = useState(false);

  if (!pendingSignIn) {
    return null;
  }

  const account = pendingSignIn.email ?? pendingSignIn.name;

  const answer = async (accept: boolean) => {
    setAnswering(true);
    await confirmPendingSignIn(accept);
    setAnswering(false);
  };

  return (
    <div className="ikon-surface ikon-handoff-backdrop" role="dialog" aria-modal="true">
      <section className="ikon-auth-container">
        <h1 className="ikon-auth-title">{account ? t('auth.confirm.title', { account }) : t('auth.confirm.titleUnknown')}</h1>
        <p className="ikon-auth-subtitle">{t('auth.confirm.hint')}</p>
        <div className="ikon-auth-phone">
          <button type="button" className="ikon-auth-email-button" disabled={answering} onClick={() => void answer(true)}>
            {t('auth.confirm.continue')}
          </button>
          <button type="button" className="ikon-auth-dismiss" disabled={answering} onClick={() => void answer(false)}>
            {t('auth.confirm.cancel')}
          </button>
        </div>
      </section>
    </div>
  );
}
