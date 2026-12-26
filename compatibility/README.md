# VISE compatibility catalog

The Windows app recognizes VISE 0.9.0 and 1.0.1 for game 1.0.2.1 without a network connection. Empty new managed copies default to 1.0.1. A recognized source keeps its own version and an existing garage keeps its own runtime. An existing installation is never a destination for automatic component delivery.

## How the check works

On desktop startup the client reads the last valid local snapshot and sends the version list to the editor. In the background it checks [the catalog on main](https://raw.githubusercontent.com/zzXTion/PROJECT-OASIS/main/compatibility/vise-compatibility.json) at most once every 24 hours. No launcher or game files are sent. The web editor and standalone CLI are offline and use the two built-ins.

The response is limited to 192 KiB, with no redirects. Its RSA-3072 / SHA-256 signature must verify against the app update public key. The two feeds have different signed format identifiers. A catalog may only add reviewed Windows x64 releases using the same component layout and game build. A conflicting or older sequence, unknown adapter, invalid signature or network error leaves the previous cache in place. A missing or unreadable cache falls back to the embedded set. The client stages the signed file under `%LOCALAPPDATA%\VI-Vehicle-Workshop\Updates` for the next desktop launch. It never updates VISE by itself.

The signed data contains exact component hashes. Download URLs and ZIP member names are constructed by the client. Root `ViceHook.dll` from the VISE bundle is separate from the workshop's optional menu runtime. Existing VISE selections are never silently converted to managed copies.

## Review a new version

1. Review upstream changes to the plugin ABI, boot sequence, VFS, menu, profile files, texture pool resolution and DGTX format. Keep existing license pins. A different runtime layout, license, game build or unsupported feature needs a client change. The catalog accepts complete sets only.
2. Compare the official Windows Runner Bundle digest with the release assets. Use isolated copies for replacement, add-on, texture, F4, sound and rollback tests. Keep source vehicles and current garage indexes intact. Check startup twice and verify both color and normal textures in game. Keep `enable_plugin_watch=false` for early loading. Do not enable `texswap.asi` alongside `vise-textures.asi`.
3. On the signing machine, use PowerShell 7 with the existing protected update identity. Start with the latest signed file in this directory. The following command updates the local file only.

```powershell
./tools/New-ViseCompatibility.ps1 -Zip $reviewedZip -Sha256 $officialDigest -KeyFile $protectedKey
```

4. Run `node --test tests/vise-compatibility.test.cjs tests/texture-paths.test.cjs tests/vise-versions.test.cjs tests/menu-upgrade-115.test.cjs`. Set `OASIS_TEST_VISE_090` and `OASIS_TEST_VISE_101` to absolute paths to the official ZIPs to exercise both managed copies. These tests use temporary directories. They do not run game components. The test checks the checked-in signature using the production public key, then uses a disposable key for invalid responses.
5. Review the decoded payload and compare the sequence, pins and exact new records. Keep the signing key outside the repository. Publication is a separate operation. The desktop client only sees the new file once it is on the configured GitHub branch.

## Current local baseline

The initial signed sequence contains both built-ins. Enabling another compatible version through the feed does not change the default version for blank copies. The 1.0.1 integration has been tested with official package contents and simulated garage state. Gameplay and texture appearance still need confirmation on a real installation.
