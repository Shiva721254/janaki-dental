# Launching the public website

Status: **prepared, not deployed.** This starts only the public website. The clinic app, its database and patient data are not part of it.

Values in `<...>` must be filled in on the server. Never commit them.

## Before the launch

- [ ] The owner confirmed the telephone number, email address, location, opening hours and the six services.
- [ ] `info@janakidental.com` exists and a test message arrives.
- [ ] The dentist approved the treatment texts, and the owner approved the privacy text.
- [ ] CI is green for the exact commit.
- [ ] The read-only checks in step 1 of `STRATO-STAGING-RUNBOOK.md` were done. At least 600 MiB of memory is free.

## Steps

Every step below changes the server or DNS and **NEEDS OWNER APPROVAL**.

1. **Copy the files and the image.** Follow step 2 of `STRATO-STAGING-RUNBOOK.md`, but only for `deploy/strato-vps/` and the `janaki-public-web` image. Check the commit and the checksums.
2. **Create `<dir>/website.env`** with `chmod 600`:
   ```
   JANAKI_PUBLIC_IMAGE=janaki-public-web:<approved-tag>
   PUBLIC_DOMAIN=janakidental.com
   WEBSITE_PROXY_NETWORK=janaki-website-proxy
   CLINIC_SITE_ALLOW_INDEXING=false
   ```
3. **Create the network and start the website:**
   ```bash
   docker network create janaki-website-proxy
   docker network connect janaki-website-proxy <existing-caddy-container>
   docker compose --env-file website.env -f docker-compose.website.yml up -d --no-build --wait
   ```
   If the existing Caddy has its own Compose file, also add the network there. Otherwise the connection is lost when Caddy is recreated.
4. **Point the web addresses to the server:** the `A` records of `janakidental.com` and `www.janakidental.com`. Add `AAAA` only if the server serves IPv6. Do not touch `MX` or `TXT` records, because email depends on them. Check with `dig +short A janakidental.com`.
5. **Add the two blocks** from `Caddyfile.website.example` to the existing Caddyfile, with the real domain. Follow step 5 of `STRATO-STAGING-RUNBOOK.md`: back up, check that the container sees the change, validate, then reload.
6. **Check as a visitor** on a phone: all four pages, the call button, `www`, and every other site on the server.
7. **Allow search engines** only after the check: set `CLINIC_SITE_ALLOW_INDEXING=true` and repeat the last command of step 3.

## Undo

1. Restore the Caddyfile backup in place, validate and reload.
2. `docker compose --env-file website.env -f docker-compose.website.yml down`
3. Restore the previous DNS values if needed.

There is no database, so nothing can be lost.
