# Unraid Community Applications template

`gamarr.xml` is the Community Applications (CA) container template for Gamarr.
It defines the image, the web UI port, and the `/config`, `/games` and
`/downloads` paths CA prompts for on install.

## Getting it listed in CA

Submit this repository once at [ca.unraid.net/submit/new](https://ca.unraid.net/submit/new):
sign in with an Unraid account, enter `https://github.com/gamarr-app/Gamarr`,
fix anything the scan reports, and confirm. After that CA rereads the template
from `main` by itself.

The scan needs `ca_profile.xml` and `LICENSE` in the repository root, and only
accepts the categories and image hosts listed in the
[format guide](https://ca.unraid.net/submit/help/repository-xml).

## Testing locally

On an unraid box, either:

- Docker tab → Add Container → Template dropdown, and paste the raw URL of
  `gamarr.xml` (the `TemplateURL` value inside the file:
  `https://raw.githubusercontent.com/gamarr-app/Gamarr/main/distribution/unraid/gamarr.xml`).
- Or drop the file into `/boot/config/plugins/dockerMan/templates-user/`.

Keep `TemplateURL` pointing at this file's raw `main` URL so CA can pick up
template updates.
