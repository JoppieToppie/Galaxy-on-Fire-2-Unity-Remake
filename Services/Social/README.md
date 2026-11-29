# Native GoF2 social service

One HTTPS service per social realm, shared by all participating clients. It does not run inside dedicated game servers and has no dependency on mods, factions, races, characters or server profile tokens.

## Deployment

Use Python 3.11+, create a virtual environment, install requirements, set GOF2_SOCIAL_DB to a writable absolute path on a persistent disk, then start:

    gunicorn --workers 2 --bind 127.0.0.1:8080 app:app

Run from this directory. Put a TLS reverse proxy in front of it. Enforce request body limits (8 KiB), per-IP connection and request limits, and an overall registration/storage quota at the deployment boundary. Do not expose the development server to the internet. Back up the SQLite database using SQLite's backup API. The application uses one writable SQLite database; do not deploy independent copies for clients that need to find each other.

In the game, open Multiplayer > Friends and enter the public HTTPS base URL (without /v1/social). For managed desktop builds, GOF2_SOCIAL_ENDPOINT can provide a default; an explicit client setting takes precedence. Distribute the same URL to all clients. No public service is hosted or bundled by this change.

## Identity and behavior

Each installation creates an RSA-2048 key pair under Unity's persistentDataPath (global-social-identity.xml). The friend code is the SHA-256 fingerprint of the public modulus. The private key never leaves the client. Back up the file securely if moving devices; losing it loses access to the corresponding social identity. There is no password recovery or multi-device synchronization. Keep the file private; local key storage is not hardware-backed.

Requests sign the exact UTF-8 JSON payload using SHA-256/RSA PKCS#1 v1.5. The server verifies signatures, clock skew and unique nonces transactionally; replayed requests are rejected. A client polls every 30 seconds and presence expires after 90 seconds. Both players must have registered with the same service before sending requests. Friend requests require explicit acceptance. Removal is mutual. Blocking also cancels a friendship or pending request. Privacy defaults to visible online but not sharing a server.

Only Relay join codes are supported for current-server presence in this implementation. LAN/direct-IP games still have friends and presence, but have no joinable location exposed. Private Relay join codes are shared only when the player has opted in to server visibility. Join from the multiplayer menu via the existing connection flow, including its normal approval checks. A presence location is client-reported, not a server-certified admission grant; no gameplay credentials or password are distributed. In-game Friends shows joinable presence but requires returning to the menu to switch servers.

If the endpoint is unavailable, the UI reports the outage and clears its snapshot rather than presenting stale status as authoritative. Gameplay is unaffected. The service stores friendship and block relationships persistently. Online status is inferred from heartbeats, not game server membership. A crashed or closed game may appear online for up to 90 seconds.

## Tests

    python -m unittest -v test_social

Unity client compilation, Android/IL2CPP crypto compatibility and actual multiplayer connection flow require Unity builds/playtests. A deployed HTTPS endpoint is needed for end-to-end tests. This is an initial self-hosted implementation, not a production-scale public identity provider; operators must enforce global abuse limits, monitoring, backups and appropriate retention.
