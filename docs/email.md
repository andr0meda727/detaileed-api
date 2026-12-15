# Email

Two systems send email, and in production both go out through [Resend](https://resend.com) from
`noreply@detaileed.com`:

| Who sends | What | How |
|---|---|---|
| The API (Notifications module) | invitation for someone who already has a login, the bookings PDF report, booking request emails | Resend HTTP API (`ResendEmailSender`) |
| Supabase Auth | sign-up confirmation, password reset, invitation for someone without a login, magic link, email change | Supabase's custom SMTP, set to Resend's SMTP server |

Supabase's built-in sender is for testing only. It delivers only to members of the Supabase team and only a few
emails an hour, so real users never get its emails.

## Configuration (`Email` section)

| Key | Production | Development |
|---|---|---|
| `Provider` | `Resend` (`appsettings.json`) | `Smtp` (`appsettings.Development.json`) |
| `From` / `FromName` | `noreply@detaileed.com` / `Detaileed` | the same |
| `ApiKey` | Resend API key, from the server's `.env` (`Email__ApiKey`) | not needed |
| `Host` / `Port` | not needed | `localhost` / `1025` (Mailpit) |

The settings are checked at startup (`EmailSettings.Read`): a missing key stops the host with
`Email:ApiKey is missing.` instead of failing the first email much later.

The API key is a secret: it goes only into the server's `.env` or into user secrets, never into a tracked file.

## Local development

`docker compose up -d` starts Mailpit. Every email the API sends shows up at http://localhost:8025, whatever the
recipient. Supabase Auth emails still go through Supabase's SMTP settings and are sent for real, because the dev
config uses the same Supabase project.

To try real sending from your machine, switch the provider in user secrets:

```bash
dotnet user-secrets set "Email:Provider" "Resend" --project Api
dotnet user-secrets set "Email:ApiKey" "re_..." --project Api
# back to Mailpit:
dotnet user-secrets remove "Email:Provider" --project Api
```

## Delivery

Consumers receive each message at least once, so every email carries an idempotency key built from the message id
and the recipient (`EmailIdempotency`). Resend keeps keys for 24 hours and sends one email per key, so a retried
message doesn't email anyone twice. When a message emails several people (a studio's owners), a retry sends only to
the ones still missing. A refused email throws: MassTransit retries the message three times (0.5 s, 5 s, 30 s), then
moves it to the endpoint's `_error` queue.

The free plan allows 100 emails a day and 3,000 a month. Past that, Resend answers 429 (`daily_quota_exceeded`) and
the emails end up in the error queue.

## Production setup

One-time steps, in Resend and Supabase:

1. **Resend → Domains → Add domain**: `detaileed.com`, region **eu-west-1** (Ireland). Add the DNS records it lists
   (DKIM `resend._domainkey`, SPF on the `send` subdomain) at the domain's DNS provider, and wait for "Verified".
   Optionally add a DMARC record (`_dmarc` TXT, e.g. `v=DMARC1; p=none;`) to improve deliverability.
2. **Resend → API Keys → Create**: permission "Sending access", limited to `detaileed.com`. Create a separate key for
   Supabase, so either one can be revoked without breaking the other.
3. **Server `.env`**: `Email__ApiKey=re_...`, then restart the container. `Provider`, `From` and `FromName` already come
   from `appsettings.json`.
4. **Supabase → Authentication → Emails → SMTP Settings**: enable custom SMTP. Host `smtp.resend.com`, port `465`,
   username `resend`, password = the Supabase API key, sender `noreply@detaileed.com`, name `Detaileed`.
   (Resend → Integrations → Supabase fills this in for you.)
5. **Supabase → Authentication → Rate Limits**: with custom SMTP the email limit starts at 30 an hour. Raise it to what
   the Resend plan allows.
6. **Supabase → Authentication → Emails → Templates**: paste the Polish templates from `docs/email-templates/`:

   | Template | File | Subject |
   |---|---|---|
   | Confirm sign up | `confirm-signup.html` | Potwierdź adres e-mail w Detaileed |
   | Invite user | `invite-user.html` | Zaproszenie do Detaileed |
   | Magic link | `magic-link.html` | Link do logowania w Detaileed |
   | Change email address | `change-email.html` | Potwierdź nowy adres e-mail |
   | Reset password | `reset-password.html` | Ustaw nowe hasło w Detaileed |
   | Reauthentication | `reauthentication.html` | Kod potwierdzający Detaileed |

   The templates link to `{{ .ConfirmationURL }}`, which works with both frontends: the customer site exchanges the
   code at `/auth/callback` and the dashboard reads `#type=` from the hash.

To check the setup: sign up on the customer site with a real address and invite an existing user from the dashboard.
Both emails should arrive, and both show up under Resend → Emails.
