# Deploying the RAGBRAI map to shell.betaporter.dev

The RAGBRAI photo map is served at **https://bryanporter.com/ragbrai/** by a small
nginx container (`ragbrai`) on the VM, behind the shared Caddy edge. It follows the
same GHCR + Watchtower pattern as Phosphor / OneBigHead — with one twist: the
**photos are not in the image**. They are delivered to the VM by `rsync` and
bind-mounted read-only, so the image stays ~90 MB and the ~916 MB of photos never
enter the registry.

```
bryanporter.com/ragbrai/*  ──Caddy handle_path (strips /ragbrai)──▶  ragbrai:80 (nginx)
                                                                       └─ /photos ← /opt/ragbrai/photos (ro bind mount)
```

## Image build (automatic, in CI)

Repo `github.com/brporter/ragbrai`. On push to `main` (touching `web/**`) the
workflow `.github/workflows/deploy.yml` builds `web/Dockerfile` and pushes
`ghcr.io/brporter/ragbrai:latest` + `:<sha>`. Watchtower on the VM redeploys within
~5 min. The image needs only the committed frontend source and
`web/public/data/ragbrai.json` (committed, 200 KB) — no photos.

**One-time:** after the first CI push, make the GHCR package
`ghcr.io/brporter/ragbrai` **public** (Package settings → Change visibility) so the
VM can pull anonymously.

## First-time VM setup (run on shell.betaporter.dev)

```sh
# 1. Deliver the photos (from your Mac, in the photo-story repo root)
rsync -avz --delete web/public/photos/  brporter@shell.betaporter.dev:/opt/ragbrai/photos/

# 2. On the VM: install the stack
sudo mkdir -p /opt/ragbrai
sudo rsync -a deploy/vm/  /opt/ragbrai/          # or scp deploy/vm/docker-compose.yml there
cd /opt/ragbrai && sudo docker compose up -d      # pulls ghcr.io/brporter/ragbrai:latest

# 3. Add the Caddy site block (already in shared-infra/Caddyfile), then reload
sudo cp ~/projects/shared-infra/Caddyfile /opt/shared/Caddyfile
cd /opt/shared && sudo docker compose exec caddy caddy reload --config /etc/caddy/Caddyfile
```

The `bryanporter.com` block in `shared-infra/Caddyfile` routes `/ragbrai/*` here and
everything else to the `bryanporter` container (see `../../brporter.github.io/deploy`).
It also needs the `bryanporter` container running and DNS pointed at the VM — see the
top-level checklist below.

## Ongoing updates

Manual CI builds publish a SHA tag unless `publish_latest` is selected on
`main`. For a controlled window, set `RAGBRAI_IMAGE` to the reviewed digest and
`RAGBRAI_WATCHTOWER=false`, then pull and recreate only `ragbrai`. Verify map
data revalidation and one photo with the existing read-only bind mount.

- **Site/app or data change:** regenerate locally if data changed
  (`dotnet run --project SiteBuilder -- <photos-dir>`), commit `web/` (incl. the updated
  `web/public/data/ragbrai.json`), push to `main`. CI rebuilds the image; Watchtower redeploys.
- **New/changed photos:** re-run `rsync … /opt/ragbrai/photos/`. No image rebuild — nginx
  serves the new files immediately. (Delete-and-resync handles removed photos.)
- **One-time (orientation fix):** derivatives are now produced with libvips
  (`brew install vips`), which auto-orients portrait photos. Rebuild them once —
  `rm -rf web/public/photos && dotnet run -c Release --project SiteBuilder -- <photos-dir>` —
  then re-`rsync`. `ragbrai.json` is unchanged, so no image rebuild is needed.

## DNS cutover (retires GitHub Pages for bryanporter.com)

At the registrar, repoint the domain from GitHub Pages to the VM:

| Record | Name | Current (GitHub Pages) | New |
|--------|------|------------------------|-----|
| A | `bryanporter.com` (apex) | 185.199.108–111.153 | **52.159.112.202** (`shell.betaporter.dev`) |
| CNAME (or A) | `www` | — | `shell.betaporter.dev` |

Apex must be an **A record** (CNAME isn't allowed at the apex unless your registrar
supports ALIAS/flattening). Once DNS propagates, Caddy auto-issues TLS. Bring up both
containers + Caddy and test with `curl --resolve bryanporter.com:443:52.159.112.202 …`
**before** flipping DNS for a zero-downtime cutover. Afterwards, disable GitHub Pages
on the `brporter.github.io` repo to avoid a stale double-build.
