
using System;
using System.Text;
using Unity.Netcode.NetcodeTime;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Relay;
using Unity.Networking.Transport.Utilities;
using UnityEngine;
using UnityEngine.Serialization;

namespace Unity.Netcode
{
    /// <summary>
    ///     Config file, allowing the package user to tweak netcode variables without having to write code.
    ///     Create as many instances as you like.
    /// </summary>
    [CreateAssetMenu(menuName = "Multiplayer/NetcodeConfig Asset", fileName = "NetcodeConfig", order = 1)]
    public class NetcodeConfig : ScriptableObject, IComparable<NetcodeConfig>
    {
        /// <summary>
        ///     The Default NetcodeConfig asset, selected in ProjectSettings via the Netcode tab,
        ///     and fetched at runtime via the PreloadedAssets. Set via <see cref="RuntimeInitializeOnLoadMethodAttribute"/>.
        /// </summary>
        public static NetcodeConfig Global { get; internal set; }

        internal const int k_CurrentVersion = 1;

        [SerializeField, HideInInspector]
        internal int m_Version = k_CurrentVersion;

        /// <summary>
        /// This is used to persist the netcode protocol version as calculated from the package
        /// version at build time so it can be accessed internally at runtime.
        /// </summary>
        [SerializeField, HideInInspector]
        internal int m_NetcodeVersion = NetworkProtocolVersion.k_FallbackNetCodeVersion;

        /// <summary> <see cref="ClientServerBootstrap"/> to either be <see cref="EnableAutomaticBootstrap"/> or <see cref="DisableAutomaticBootstrap"/>.</summary>
        public enum AutomaticBootstrapSetting
        {
            /// <summary>ENABLES the default <see cref="Unity.Entities.ICustomBootstrap"/> Entities bootstrap.</summary>
            EnableAutomaticBootstrap = 1,
            /// <summary>DISABLES the default <see cref="Unity.Entities.ICustomBootstrap"/> Entities bootstrap.</summary>
            /// <remarks>Only the Local world will be created, as if you called <see cref="ClientServerBootstrap.CreateLocalWorld"/>.</remarks>
            DisableAutomaticBootstrap = 0,
        }

        /// <summary>
        /// Which client-hosted mode to use.
        /// </summary>
        public enum HostWorldMode
        {
            /// <summary>
            /// A local client and server world are used to host a server on a client. A local IPC connection is used for communication between the two.
            /// </summary>
            BinaryWorlds = 0,

            /// <summary>
            /// This world acts as both client and server. There's no client to server connection, only a listening driver. A fake connection entity is generated for convenience.
            /// </summary>
            SingleWorld = 1,
        }

        /// <summary>
        /// Whether the client prediction loop runs partial ticks. Refer to <see cref="PartialTickModeSelection"/>.
        /// </summary>
        public enum PartialTickMode
        {
            /// <summary>
            /// The prediction loop ends each frame with a partial tick covering the time elapsed since the last full tick (<see cref="NetworkTime.IsPartialTick"/>).
            /// Predicted ghosts move every frame and input is previewed immediately, at the cost of rolling back and re-simulating that partial step every frame.
            /// </summary>
            PartialTicks = 0,
            /// <summary>
            /// The prediction loop only runs full ticks. On frames that fall between two ticks, predicted ghosts don't move: to smooth their
            /// rendered transform in between, enable <see cref="BaseGhostSettings.FullTickSmoothing"/> on the ghost prefab.
            /// Input gathered during such a frame is first simulated when its tick runs in full, adding up to one tick of input latency.
            /// Simpler mental model (every predicted step is a whole tick, like a classic FixedUpdate) and less CPU (no per-frame partial resimulation).
            /// The default.
            /// </summary>
            FullTicksOnly = 1,
        }

        /// <summary>
        /// Internal version of the obsoleted public <see cref="IsGlobalConfig" /> field.
        /// Only one <see cref="NetcodeConfig"/> asset should have this field set to true.
        /// </summary>
        /// <remarks>
        /// This field is used to pull the <see cref="NetcodeClientAndServerSettings.GlobalNetcodeConfig" /> setting into the build.
        /// This is needed because ScriptableSingletons are only available in the editor.
        /// This field set in <see cref="NetcodeConfigEditor.ValidateConfig"/>
        /// </remarks>
        /// <remarks>
        /// This field will removed by MTT-15267.
        /// After that ticket, the only config that should be included in the build is the one set by the <see cref="NetcodeClientAndServerSettings.GlobalNetcodeConfig" /> setting.
        /// </remarks>
        [SerializeField, FormerlySerializedAs("IsGlobalConfig")]
        internal bool m_IsGlobalConfig;

        /// <summary>
        /// Marks which single <see cref="NetcodeConfig"/> is the global one so builds can resolve it deterministically.
        /// </summary>
        /// <remarks>
        /// <para>
        /// DEPRECATED: Support for multiple <see cref="NetcodeConfig"/> assets is being removed. The single global config
        /// is now resolved via <c>NetcodeClientAndServerSettings.instance.GlobalNetcodeConfig</c> (in the Editor) and via the
        /// single preloaded asset (in builds). This field is retained only so that builds can continue to resolve the global
        /// config deterministically while existing user projects are migrated. It is set automatically during the build
        /// pre-process step; you should not need to set it manually.
        /// </para>
        /// <para>
        /// TODO (6.8): Remove this entirely (MTT-15267). By then, the build pre-processor should be marking all non-global configs
        /// with <c>HideFlags.DontSaveInBuild</c> so that only the single global config is ever loaded at runtime, making this
        /// flag (and the deterministic sort in <see cref="CompareTo"/>) unnecessary.
        /// </para>
        /// </remarks>
        [Obsolete("Support for multiple NetcodeConfigs is deprecated. There can only be one global config, resolved via NetcodeClientAndServerSettings.instance.GlobalNetcodeConfig (Editor) or the single preloaded asset (builds). This field is now managed automatically by the build pre-processor and will be removed. (RemovedAfter 6.8)", true)]
        public bool IsGlobalConfig
        {
            get => m_IsGlobalConfig;
            set => m_IsGlobalConfig = value;
        }

        /// <summary>
        ///     Denotes if the ClientServerBootstrap (or any derived version of it) should be triggered on game boot. Project-wide
        ///     setting, overridable via the OverrideAutomaticNetcodeBootstrap MonoBehaviour.
        /// </summary>
        [Header("Netcode")]
        [Tooltip("Denotes if the ClientServerBootstrap (or any derived version of it) should be triggered on game boot. Project-wide setting (when this config is applied in the Netcode tab), overridable via the OverrideAutomaticNetcodeBootstrap MonoBehaviour.")] [SerializeField]
        public AutomaticBootstrapSetting EnableClientServerBootstrap = AutomaticBootstrapSetting.EnableAutomaticBootstrap;

        /// <summary>
        /// Denotes which client-hosted server world mode to use. Single world mode will create a world that acts as both client and server. Binary world mode will create a client and a server world, connected together through intra-process communication (IPC). Defaults to <see cref="HostWorldMode.SingleWorld"/>.
        /// </summary>
        /// <remarks>
        /// Once this is set, the expectation is that users will create their whole project with this assumption. This shouldn't be something you change lightly once in a while to test things. This should be commited to your project's source control.
        /// </remarks>
        [Tooltip("Denotes which client-hosted server world mode to use. Single world mode will create a world that acts as both client and server. Binary world mode will create a client and a server world, connected together through intra-process communication (IPC).")]
        [SerializeField]
        public HostWorldMode HostWorldModeSelection = HostWorldMode.SingleWorld;

        /// <summary>
        /// Whether the client prediction loop runs partial ticks (<see cref="NetworkTime.IsPartialTick"/>) on frames that fall between two full ticks.
        /// Applies to everything in the <see cref="PredictedSimulationSystemGroup"/>, ECS systems and <see cref="GhostBehaviour.PredictionUpdate"/> alike.
        /// Defaults to <see cref="PartialTickMode.FullTicksOnly"/>. Project wide, read when worlds are created.
        /// </summary>
        /// <remarks>
        /// Outside the prediction loop, <see cref="NetworkTime.IsPartialTick"/> and <see cref="NetworkTime.ServerTickFraction"/> still describe the frame's position between ticks in both modes.
        /// Single-world hosts never run partial ticks regardless of this setting, refer to <see cref="BaseGhostSettings.FullTickSmoothing"/>.
        /// </remarks>
        // Dev note: field initializer and Reset(): Unity runs the constructor for loaded assets too, but only sends the Reset message to assets created in the editor.
        // Assets saved before this setting existed thus keep partial ticks, new assets get FullTicksOnly from Reset().
        // Dev note: client prediction only for now, this option may later also decide whether a single-world host runs partial ticks.
        [Tooltip("Whether the client prediction loop runs a partial tick on frames that fall between two full ticks. Full Ticks Only (the default) skips it, which saves the per-frame partial resimulation, but adds up to one tick of input latency. Enable Full Tick Smoothing on your ghost prefabs to interpolate their visuals between full ticks.")]
        [SerializeField]
        public PartialTickMode PartialTickModeSelection = PartialTickMode.PartialTicks;

        /// <summary>
        /// Denotes when netcode takes control over the Physics simulation stepping, for both Unity.Physics and GameObject PhysX physics.
        /// Note: A <c>NetcodePhysicsConfig</c> baked into a scene overrides this value, unless set to <see cref="PhysicGroupRunMode.InheritOrAuto"/>.
        /// Note2: When netcode takes control, we tick physics at <b>Prediction Loop</b> and/or <see cref="Unity.Netcode.ClientServerTickRate.SimulationTickRate"/> cadence.
        /// </summary>
        [Tooltip("When netcode steps physics, for both Unity Physics and GameObject physics. When netcode takes control, we tick physics at <b>Prediction Loop</b> and/or <b>SimulationTickRate</b> cadence.")]
        public PhysicGroupRunMode PhysicsRunMode = PhysicGroupRunMode.AlwaysRun;

        /// <summary>
        /// When enabled (the default), Netcode adds <see cref="NetworkStreamInGame"/> to a connection on both the client and the server
        /// as soon as it's fully connected (when its <see cref="NetworkId"/> has been assigned), so snapshots and commands start flowing immediately.
        /// When disabled, connections only process RPCs until your game logic adds <see cref="NetworkStreamInGame"/> manually.
        /// </summary>
        [Tooltip("When enabled (the default), connections are placed in-game (NetworkStreamInGame) on both the client and the server as soon as they're fully connected (have a NetworkId), so snapshots and commands start flowing immediately. Disable this to keep connections RPC-only until your game logic adds NetworkStreamInGame itself.")]
        [SerializeField]
        public bool AutomaticStateReplication = true;

        // TODO - Add a helper link to open the NetDbg when viewing the NetConfig asset.
        /// <inheritdoc cref="Unity.Netcode.ClientServerTickRate" path="/summary"/>
        public ClientServerTickRate ClientServerTickRate;
        /// <inheritdoc cref="Unity.Netcode.ClientTickRate"/>
        public ClientTickRate ClientTickRate;
        // TODO - World creation options.
        // TODO - Thin Client options.
        /// <inheritdoc cref="Unity.Netcode.GhostSendSystemData"/>
        public GhostSendSystemData GhostSendSystemData;
        // TODO - Importance.
        // TODO - Relevancy.

        // Transport:
        /// <inheritdoc cref="NetworkConfigParameter.connectTimeoutMS"/>
        [Tooltip("Time between connection attempts, in milliseconds.")]
        [Min(1)]
        public int ConnectTimeoutMS;

        /// <inheritdoc cref="NetworkConfigParameter.maxConnectAttempts"/>
        [Tooltip("Maximum number of connection attempts to try. If no answer is received from the server after this number of attempts, a <b>Disconnect</b> event is generated for the connection.")]
        [Min(1)]
        public int MaxConnectAttempts;

        /// <inheritdoc cref="NetworkConfigParameter.disconnectTimeoutMS"/>
        [Tooltip("Inactivity timeout for a connection, in milliseconds. If nothing is received on a connection for this amount of time, it is disconnected (a <b>Disconnect</b> event will be generated).\n\nTo prevent this from happening when the game session is simply quiet, set <b>heartbeatTimeoutMS</b> to a positive non-zero value.")]
        [Min(1)]
        public int DisconnectTimeoutMS;

        /// <inheritdoc cref="NetworkConfigParameter.heartbeatTimeoutMS"/>
        [Tooltip("Time after which if nothing from a peer is received, a heartbeat message will be sent to keep the connection alive. Prevents the <b>disconnectTimeoutMS</b> mechanism from kicking when nothing happens on a connection. A value of 0 will disable heartbeats.")]
        [Min(1)]
        public int HeartbeatTimeoutMS;

        /// <inheritdoc cref="NetworkConfigParameter.reconnectionTimeoutMS"/>
        [Tooltip("Time after which to attempt to re-establish a connection if nothing is received from the peer. This is used to re-establish connections for example when a peer's IP address changes (e. g. mobile roaming scenarios).\n\nTo be effective, should be less than <b>disconnectTimeoutMS</b> but greater than <b>heartbeatTimeoutMS</b>.\n\nA value of 0 will disable this functionality.")]
        [Min(1)]
        public int ReconnectionTimeoutMS;

        /// <inheritdoc cref="NetcodeConfigConstants.GhostPrefabLoadingTimeout"/>
        [Tooltip(@"Missing ghost prefabs on the client will not result in an error until this timeout timer has expired. Starts when the first instance of the ghost prefab is seen in a snapshot. A value of `0` will result in immediate errors if the client doesn't have a ghost prefab already loaded by the time it's needed and `-1` means it will never fail.

With a non-zero value the clients also report which ghost prefabs they have loaded, and the server only streams those types. Client and server must use the same setting.")]
        [Min(-1)]
        public int GhostPrefabLoadingTimeout = -1;

        /// <summary>
        ///     Capacity of the send queue (per pipeline-stage) on the client.
        ///     This should be the maximum number of packets expected to be sent by the client in a single update (i.e. each render frame).
        ///     Broad recommendation: 8 If not memory constrained, else use minimum, as it can affect Reliable and Fragmentation pipeline throughput.
        /// </summary>
        /// <seealso cref="NetworkConfigParameter.sendQueueCapacity"/>
        [Tooltip(@"Capacity of the send queue (per pipeline-stage) on the client.
This should be the maximum number of packets expected to be sent by the client, per pipeline-stage, in a single update (i.e. each render frame).

Recommended value: 8 if not memory constrained, else minimum, as it can affect Reliable and Fragmentation pipeline throughput.
Default value: 64 i.e. <b>NetcodeConfigConstants.ClientSendQueueCapacity</b>")]
        [Min(4)]
        public int ClientSendQueueCapacity;

        /// <summary>
        ///     Capacity of the receive queue (per pipeline-stage) on the client.
        ///     This should be the maximum number of in-flight packets expected to be received by the client - from the
        ///     server - during a worst-case frame (like if the client executable stalls).
        ///     Broad recommendation: 64.
        /// </summary>
        /// <seealso cref="NetworkConfigParameter.receiveQueueCapacity"/>
        [Tooltip(@"Capacity of the receive queue (per pipeline-stage) on the client.
This should be the maximum number of in-flight packets expected to be received by the client - from the
server - during a worst-case frame (like if the client executable stalls).

Broad recommendation: 64.
Default value: 64 i.e. <b>NetcodeConfigConstants.ClientReceiveQueueCapacity</b>")]
        [Min(8)]
        public int ClientReceiveQueueCapacity;

        /// <summary>
        ///     Capacity of the send queue (per pipeline-stage) on the server.
        ///     This should be a multiple (likely 1) of the maximum number of packets expected to be sent by the server, across all
        ///     connections, on a per pipeline-stage basis, in a single update (i.e. each render frame).
        ///     Broad recommendations: For 2 players, ~64. For 100 players, ~100. For 1k players, ~1k.
        /// </summary>
        /// <example><c>1 packet per pipeline-stage, per connection, for a game supporting, at most, 512 players per server.</c></example>
        /// <seealso cref="NetworkConfigParameter.sendQueueCapacity"/>
        [Tooltip(@"Capacity of the send queue (per pipeline-stage) on the server.
This should be a multiple of the maximum number of packets expected to be sent by the server, across all connections, on a per pipeline-stage basis, in a single update (i.e. each render frame).

For 2 players, ~128. For 100 players, ~512. For 1k players, ~1k.
<i>If memory constrained, use minimum, but note it can affect Reliable and Fragmentation pipeline throughput.
Default value: 512 i.e. <b>NetworkParameterConstants.SendQueueCapacity</b>")]
        [Min(16)]
        public int ServerSendQueueCapacity;

        /// <summary>
        ///     Capacity of the receive queue (per pipeline-stage) on the server.
        ///     This should be the maximum number of in-flight packets - expected to be sent across by the maximum supported
        ///     number of connected clients - to the server - arriving within a worst-case server game loop update.
        ///     Broad recommendations: For 2 players, ~64. For 100 players, ~512. For 1k players, ~1.2k.
        /// </summary>
        /// <seealso cref="NetworkConfigParameter.receiveQueueCapacity"/>
        [Tooltip(@"Capacity of the receive queue (per pipeline-stage) on the server.
This should be the maximum number of in-flight packets - expected to be sent across by the maximum supported
number of connected clients - to the server - arriving within a worst-case server game loop update.

Broad recommendations: For 2 players, ~64. For 100 players, ~512. For 1k players, ~1.2k.
Default value: 512 i.e. <b>NetworkParameterConstants.ReceiveQueueCapacity</b>")]
        [Min(64)]
        public int ServerReceiveQueueCapacity;

        /// <inheritdoc cref="NetworkConfigParameter.maxMessageSize"/>
        /// <remarks>
        /// Please use <see cref="GhostSendSystemData.DefaultSnapshotPacketSize"/> to allow fragmented snapshots over multiple packets.
        /// </remarks>
        [Tooltip("Maximum size of a packet that can be sent by the transport.\nPlease use GhostSendSystemData.DefaultSnapshotPacketSize to allow fragmented snapshots over multiple packets.\n\nNote that this size includes any headers that could be added by the transport (e. g. headers for DTLS or pipelines), which means the actual maximum message size that can be sent by a user is slightly less than this value.\n\nTo find out what the size of these headers is, use MaxHeaderSize(NetworkPipeline).\n\nIt is possible to send messages larger than that by sending them through a pipeline with a FragmentationPipelineStage. These headers do not include those added by the OS network stack (like UDP or IP).")]
        [Range(64, NetworkParameterConstants.AbsoluteMaxMessageSize)]
        public int MaxMessageSize;

        internal NetcodeConfig()
        {
            // Note that these will be clobbered by any ScriptableObject in-place deserialization.
            ResetSharedDefaults();
        }

        /// <summary>Setup default values.</summary>
        // Also the Unity Reset message: sent to assets created in the editor, not to loaded ones. Defaults that only apply to new assets go here, not in the constructor.
        public void Reset()
        {
            ResetSharedDefaults();
            PartialTickModeSelection = PartialTickMode.FullTicksOnly;
        }

        void ResetSharedDefaults()
        {
            ClientServerTickRate = default;
            ClientServerTickRate.ResolveDefaults();
            ClientServerTickRate.NetworkTickRate = 0; // Special case: For the config, let this be "dynamic" i.e. zero.

            ClientTickRate = NetworkTimeSystem.DefaultClientTickRate;
            GhostSendSystemData = default;
            GhostSendSystemData.Initialize();

            ResetIfDefault(ref ConnectTimeoutMS, NetworkParameterConstants.ConnectTimeoutMS);
            ResetIfDefault(ref MaxConnectAttempts, NetworkParameterConstants.MaxConnectAttempts);
            ResetIfDefault(ref DisconnectTimeoutMS, NetworkParameterConstants.DisconnectTimeoutMS);
            ResetIfDefault(ref HeartbeatTimeoutMS, NetworkParameterConstants.HeartbeatTimeoutMS);
            ResetIfDefault(ref ReconnectionTimeoutMS, NetworkParameterConstants.ReconnectionTimeoutMS);
            ResetIfDefault(ref GhostPrefabLoadingTimeout, NetcodeConfigConstants.GhostPrefabLoadingTimeout);
            ResetIfDefault(ref ClientReceiveQueueCapacity, NetcodeConfigConstants.ClientReceiveQueueCapacity);
            ResetIfDefault(ref ClientSendQueueCapacity, NetcodeConfigConstants.ClientSendQueueCapacity);
            ResetIfDefault(ref ServerReceiveQueueCapacity, NetworkParameterConstants.ReceiveQueueCapacity);
            ResetIfDefault(ref ServerSendQueueCapacity, NetworkParameterConstants.SendQueueCapacity);
            ResetIfDefault(ref MaxMessageSize, NetworkParameterConstants.MaxMessageSize);

            static void ResetIfDefault<T>(ref T value, T defaultValue)
                where T : IEquatable<T>
            {
                if (value.Equals(default))
                    value = defaultValue;
            }
        }

        /// <summary>
        ///     Fetch the existing NetcodeConfig (from Resources), or, if not found, create one.
        /// </summary>
        /// <remarks><see cref="RuntimeInitializeLoadType.AfterAssembliesLoaded"/> guarantees that this is called BEFORE Entities initialization.</remarks>
        /// <returns></returns>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        private static void RuntimeInitializeGlobalConfig()
        {
            if (Application.isEditor)
            {
                void OnQuit()
                {
                    Application.quitting -= OnQuit;
                    FindAndAssignGlobalConfig(); // resetting it to the default global config if playmode code changed it at runtime. This way this can be accessed from editor time scripts with the expected idempotent value (the editor should behave the same way before and after playmode)
                }

                Application.quitting += OnQuit;
            }

            FindAndAssignGlobalConfig();
        }

        internal static void FindAndAssignGlobalConfig()
        {
            var configs = Resources.FindObjectsOfTypeAll<NetcodeConfig>();
            // CompareTo sorts the deterministically-chosen global config (IsGlobalConfig == true) to index 0.
            // TODO (6.8): Once the build pre-processor strips non-global configs via HideFlags.DontSaveInBuild and we rely on the project settings for the source of truth, builds will only ever load a single config, so this whole method can be removed.
            Array.Sort(configs);
            if (configs.Length > 0)
            {
                // In builds only the single global config is added to the preloaded assets, so finding more than one
                // here implies either an in-Editor session (where all loaded assets are visible) or a user project that
                // still ships multiple configs. Multiple configs are deprecated: warn loudly but keep resolving
                // deterministically (via the sort above) so existing projects don't hard-break.
                NetcodeConfig erringConfig = default;
                var errSb = new StringBuilder($"[NetcodeConfig] Discovered {configs.Length} loaded NetcodeConfig assets. Support for multiple NetcodeConfigs is deprecated (RemovedAfter 6.8); there should only be a single global config. Using '{configs[0].name}'.");
                bool isUsingGlobalConfig = false;
                for (var i = 0; i < configs.Length; i++)
                {
                    var config = configs[i];
                    errSb.Append($"\n[{i}] '{config.name}' (global: {config.m_IsGlobalConfig})");
                    if (i != 0 && config.m_IsGlobalConfig && isUsingGlobalConfig)
                    {
                        erringConfig = config;
                        errSb.Append($"\t <-- Expected this NOT to have IsGlobalConfig set!");
                    }
                    isUsingGlobalConfig |= config.m_IsGlobalConfig;
                }

                if (configs.Length > 1)
                {
                    errSb.Append("\nPlease remove the extra NetcodeConfig asset(s) and keep only the one selected in Project Settings > Multiplayer. Duplicate configs (e.g. from copy/paste) will be excluded from future builds.");
                    if (erringConfig)
                    {
                        errSb.Append("\nThis also implies an error during ProjectSettings selection! Please open the ProjectSettings and re-apply the NetcodeConfig!");
                        Debug.LogError(errSb, erringConfig);
                    }
                    else
                    {
                        Debug.LogWarning(errSb, configs[0]); // TODO (6.8) this should become an invalid case and an error. The current warning here executes in both playmode and in builds.
                    }
                }

                Global = configs[0];
            }
            else
            {
                Debug.LogError($"No {nameof(NetcodeConfig)} found, generating one for this session. This won't be saved. To fix this error, open your Project Settings and go to the Multiplayer section which will automatically create the appropriate config. Or create a new config using Assets/Create/Multiplayer/NetcodeConfig Asset.");
                var newInstance = ScriptableObject.CreateInstance<NetcodeConfig>();
                newInstance.Reset();
                Global = newInstance;
            }
        }

        /// <summary>
        ///     Makes Find deterministic.
        /// </summary>
        /// <param name="other">Instance of <see cref="NetcodeConfig"/></param>
        /// <returns>Whether the config and names match.</returns>
        public int CompareTo(NetcodeConfig other)
        {
            // TODO (6.8): Remove the IsGlobalConfig tie-break once non-global configs are stripped from builds; only the
            // name comparison should be needed (or this whole comparer can go if multiple configs are fully removed).
            if (m_IsGlobalConfig != other.m_IsGlobalConfig)
                return -m_IsGlobalConfig.CompareTo(other.m_IsGlobalConfig);
            return string.Compare(name, other.name, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Constants used as default values for netcode config options.
    /// </summary>
    public struct NetcodeConfigConstants
    {
        /// <summary>
        /// Default amount of time after which a missing ghost prefab on the client will result in
        /// an error and forced disconnect from the server.
        /// With a non-zero value the clients also report which ghost prefabs they have loaded, so they can load
        /// them in any order and the server only streams ghosts of the loaded types.
        /// </summary>
        /// <value>Timeout in seconds.</value>
        public const int GhostPrefabLoadingTimeout = 0;

        /// <summary>
        /// Capacity of the receive queue (per pipeline-stage) on the client.
        /// This should be the maximum number of in-flight packets expected to be received by the client - from the
        /// server - during a worst-case frame (like if the client executable stalls).
        /// </summary>
        public const int ClientReceiveQueueCapacity = 64;

        /// <summary>
        /// Capacity of the send queue (per pipeline-stage) on the client.
        /// This should be the maximum number of packets expected to be sent by the client, per pipeline-stage, in a single update (i.e. each render frame).
        /// </summary>
        public const int ClientSendQueueCapacity = 64;
    }
}
