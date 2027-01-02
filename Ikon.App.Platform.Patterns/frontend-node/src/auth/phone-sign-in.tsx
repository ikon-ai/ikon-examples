import { useState } from 'react';
import { useAuth, usePhoneSignIn } from '@ikonai/sdk-react-ui';
import { useI18n } from '../i18n/i18n';

// A sign-in code is six digits. The length is set here until the published SDK exports it
const CODE_LENGTH = 6;
const codeDigits = (text: string) => text.replace(/\D/g, '').slice(0, CODE_LENGTH);

interface PhoneSignInProps {
  disabled?: boolean;
  onAttempt?: () => void;
}

const PHONE_ICON = (
  <svg viewBox="0 0 24 24" width="20" height="20" fill="currentColor">
    <path d="M17 1.01 7 1c-1.1 0-2 .9-2 2v18c0 1.1.9 2 2 2h10c1.1 0 2-.9 2-2V3c0-1.1-.9-1.99-2-1.99zM17 19H7V5h10v14z" />
  </svg>
);

export function PhoneSignIn({ disabled, onAttempt }: PhoneSignInProps) {
  const { t } = useI18n();
  const [showing, setShowing] = useState(false);
  const phoneSignIn = usePhoneSignIn(showing);

  if (!showing) {
    return (
      <div className="ikon-auth-buttons">
        <button
          type="button"
          className="ikon-auth-login-button ikon-auth-login-button-phone"
          disabled={disabled}
          onClick={() => {
            onAttempt?.();
            setShowing(true);
          }}
        >
          {PHONE_ICON}
          {t('auth.phone.button')}
        </button>
      </div>
    );
  }

  if (phoneSignIn?.status === 'failed' || phoneSignIn?.status === 'denied') {
    return (
      <div className="ikon-auth-phone">
        {phoneSignIn.status === 'failed' ? <div className="ikon-auth-error">{t('auth.phone.failed')}</div> : <p className="ikon-auth-phone-hint">{t('auth.phone.denied')}</p>}
        <button type="button" className="ikon-auth-email-button" onClick={() => setShowing(false)}>
          {t('auth.phone.back')}
        </button>
      </div>
    );
  }

  if (phoneSignIn?.status !== 'waiting') {
    return (
      <div className="ikon-auth-phone">
        <span className="ikon-auth-email-spinner" />
      </div>
    );
  }

  return (
    <div className="ikon-auth-phone">
      <img className="ikon-auth-phone-qr" src={`data:image/svg+xml;charset=utf-8,${encodeURIComponent(phoneSignIn.qrSvg)}`} alt={t('auth.phone.qrAlt')} />
      <span className="ikon-auth-phone-code">{phoneSignIn.confirmationCode}</span>
      <p className="ikon-auth-phone-hint">{t('auth.phone.hint')}</p>
    </div>
  );
}

export function HandoffPrompt() {
  const { t } = useI18n();
  const { handoffPrompt, answerHandoff, dismissHandoff } = useAuth();
  const [answering, setAnswering] = useState(false);
  const [code, setCode] = useState('');

  if (!handoffPrompt) {
    return null;
  }

  // The person types the code from the other screen; this page is never sent it, so a QR code someone
  // else's screen made cannot be approved from here without that screen in front of the person
  const answer = async (approve: boolean) => {
    setAnswering(true);
    await answerHandoff(approve ? { approve: true, confirmationCode: code } : { approve: false });
    setAnswering(false);
  };

  return (
    <div className="ikon-surface ikon-handoff-backdrop" role="dialog" aria-modal="true">
      <section className="ikon-auth-container">
        {handoffPrompt.status === 'asking' ? (
          <>
            <h1 className="ikon-auth-title">{t('auth.handoff.title')}</h1>
            <p className="ikon-auth-subtitle">{handoffPrompt.request.browser ?? new URL(handoffPrompt.request.appOrigin).host}</p>
            <form
              className="ikon-auth-phone"
              onSubmit={(event) => {
                event.preventDefault();
                void answer(true);
              }}
            >
              <p className="ikon-auth-phone-hint">{t('auth.handoff.hint')}</p>
              <input
                type="text"
                value={code}
                onChange={(event) => setCode(codeDigits(event.target.value))}
                onPaste={(event) => {
                  event.preventDefault();
                  setCode(codeDigits(event.clipboardData.getData('text')));
                }}
                aria-label={t('auth.handoff.codeLabel')}
                className="ikon-auth-code-input"
                disabled={answering}
                autoComplete="off"
                data-1p-ignore
                data-bwignore
                data-lpignore="true"
                data-form-type="other"
                inputMode="numeric"
                spellCheck={false}
                required
              />
              <button type="submit" className="ikon-auth-email-button" disabled={answering || code.length !== CODE_LENGTH}>
                {t('auth.handoff.approve')}
              </button>
              <button type="button" className="ikon-auth-dismiss" disabled={answering} onClick={() => void answer(false)}>
                {t('auth.handoff.deny')}
              </button>
            </form>
          </>
        ) : (
          <>
            <p className="ikon-auth-subtitle">
              {handoffPrompt.status === 'approved'
                ? t('auth.handoff.approved')
                : handoffPrompt.status === 'expired'
                  ? t('auth.handoff.expired')
                  : handoffPrompt.status === 'wrong-code'
                    ? t('auth.handoff.wrongCode')
                    : t('auth.handoff.failed')}
            </p>
            <button type="button" className="ikon-auth-email-button" onClick={dismissHandoff}>
              {t('auth.handoff.close')}
            </button>
          </>
        )}
      </section>
    </div>
  );
}
