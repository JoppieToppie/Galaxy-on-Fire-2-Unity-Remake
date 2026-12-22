# Local network admission and parsing patches

Based on Unity Netcode for GameObjects 3.2.1, registry cache abbbc7a69bd0. Original per-file SHA-256 values are in GOF2-VENDOR-PROVENANCE.json. Documentation images and vendor test fixtures are omitted; runtime, editor, sample, licensing and version metadata are preserved. No Unity package version upgrade is included.

Runtime/Transports/UTP/BatchedReceiveQueue.cs and UnityTransport.cs change framing behavior: reject nonpositive or >4 MiB frame lengths; cap buffered incomplete input at 4 MiB + 64 KiB before allocation; disconnect the offending connection on invalid framing. Preserve ordinary fragments, multiple batched messages, send semantics and transport encryption.

TransportSecurityTests cover frame-length validation and bounded buffering. The upper bound accommodates game RPC chunks (4,000 bytes) and compact pose packets (1,100 bytes).

When updating NGO, verify whether upstream includes equivalent bounds and remove this patch only after TransportSecurityTests and the paired runtime suite pass. Never patch Library/PackageCache: this embedded copy and the lockfile make the fix survive clean imports and player builds.

FastBufferReader.cs also rejects negative/wrapping byte counts, verifies managed destination capacity, and validates array sizes before allocation. Variable-width collections are capped at 4,096 entries and FixedString allocation at 4 MiB. NetworkMessageManager.cs checks unsigned message sizes before signed conversion and drops incomplete message headers without throwing out of the receive loop. These reader limits apply in release players too. ReaderBoundaryTests cover impossible read lengths; additional fixtures cover destination buffers and allocation-before-validation.

NetworkManager.cs exposes an optional application receive policy. NetworkManagerHooks.cs checks it BEFORE framework rejection diagnostics and deserialization, and omits full raw packet copies/hex dumps in rejection messages. GOF2 uses this to quarantine gameplay traffic and reject client attempts to invoke server-only message handlers, including on a listen host. Application policy changes must retain the required connection request and admission message controls.

Runtime/AssemblyInfo.cs adds Editor-only internals access for GoF2.Tests so tests can call the actual SDK pre-deserialization hook. The fixture constructs and disposes a real message manager with an empty test provider; it does not depend on runtime-only ILPP table initialization.

Built-in observer lists and message version tables now verify both collection size and remaining input before allocating. Connection approval enforces the application object-spawn policy for its embedded snapshot. The change keeps the existing wire format.

The `UNIFIED_NETCODE` version define in the assembly definitions is given a range no release matches. Netcode for Entities 7.2.0 and later would switch it on, and with it the package's UnifiedBootstrap, which takes the place of the game's NoEntitiesBootstrap and creates an Entities world at startup ("Multiple custom ICustomBootstrap specified"). The game has no ghost prefabs and doesn't use the unified mode. Keep this when updating NGO unless the unified mode is wanted.
