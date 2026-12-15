# Deploying the RAGBRAI map to shell.betaporter.dev

The RAGBRAI photo map is served at **https://bryanporter.com/ragbrai/** by a small
nginx container (`ragbrai`) on the VM, behind the shared Caddy edge. The
**photos are not in the image**. They are delivered to the VM by `rsync` and
bind-mounted read-only, so the image stays ~90 MB and the ~916 MB of photos never
enter the registry.

```
bryanporter.com/ragbrai/*  ──Caddy handle_path (strips /ragbrai)──▶  ragbrai:80 (nginx)
                                                                       └─ /photos ← /opt/ragbrai/photos (ro bind mount)
```

## Image releases

CI publishes image candidates to GHCR. Copy the digest from the successful
workflow summary into `ragbrai.ragbrai` in [shared/images.json](https://github.com/brporter/shared/blob/main/images.json).
Merge a separate PR there to deploy. Publishing a tag leaves production unchanged.
[Shared](https://github.com/brporter/shared) owns production Compose files, routes and rollback.

Upload photos with `rsync -avz web/public/photos/ shell.betaporter.dev:/opt/ragbrai/photos/`. Verify the JSON and a photo after each release.

- **Site/app or data change:** regenerate locally if data changed
  (`dotnet run --project SiteBuilder -- <photos-dir>`), commit `web/` (incl. the updated
  `web/public/data/ragbrai.json`), push to `main`. CI publishes a new candidate.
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
