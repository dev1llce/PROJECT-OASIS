# VISE compatibility catalog

The Windows app recognizes VISE 0.9.0 and 1.0.1 for game 1.0.2.1 without a network connection. Empty new managed copies default to 1.0.1. A recognized source keeps its own version and an existing garage keeps its own runtime. An existing installation is never a destination for automatic component delivery.

## How the check works

On desktop startup the client reads the last valid local snapshot and sends the version list to the editor. In the background it checks [the catalog on main](https://raw.githubusercontent.com/zzXTion/PROJECT-OASIS/main/compatibility/vise-compatibility.json) at most once every 24 hours. No launcher or game files are sent. The web editor and standalone CLI are offline and use the two built-ins.

The response is limited to 192 KiB, with no redirects. Its RSA-3072 / SHA-256 signature must verify against the app update public key. The two feeds have different signed format identifiers. A catalog may only add reviewed Windows x64 releases using the same component layout and game build. A conflicting or older sequence, unknown adapter, invalid signature or network error leaves the previous cache in place. A missing or unreadable cache falls back to the embedded set. The client stages the signed file under `%LOCALAPPDATA%\VI-Vehicle-Workshop\Updates` for the next desktop launch. It never updates VISE by itself.

The signed data contains exact component hashes. Download URLs and ZIP member names are constructed by the client. Root `ViceHook.dll` from the VISE bundle is separate from the workshop's optional menu runtime. Existing VISE selections are never silently converted to managed copies.
