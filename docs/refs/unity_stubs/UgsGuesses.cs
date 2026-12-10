// GUESSES, and the name says so.
//
// Every other file in unity_stubs/ stands in for an API that is known: uGUI's Button
// has an onClick, the Input System has a ButtonControl, and the stub is a transcription.
// This one is not. The container these were written in cannot reach docs.unity.com or
// packages.unity.com -- the proxy answers 403 to both -- so the Unity Gaming Services
// surface below was written from memory and shaped to fit the calls UgsQueue makes.
//
// What a green compile_check therefore proves about UgsQueue.cs: that it is internally
// consistent, that its syntax is right, and that nothing else in the project broke. What
// it does NOT prove is that any of these names exist. Unity's own compiler is the check
// that matters, and these stubs are here so one unverifiable file does not take the
// whole suite red while that check is pending.
//
// When Unity disagrees, Unity is right. Correct the real file first, then correct these
// to match, so the next person reading them is not misled twice.

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Unity.Services.Core
{
    public enum ServicesInitializationState { Uninitialized, Initializing, Initialized }

    public static class UnityServices
    {
        public static ServicesInitializationState State { get; set; }
        public static Task InitializeAsync() => Task.CompletedTask;
    }
}

namespace Unity.Services.Authentication
{
    public static class AuthenticationService
    {
        public static IAuthenticationService Instance { get; } = null;
    }

    public interface IAuthenticationService
    {
        bool IsSignedIn { get; }
        string PlayerId { get; }
        string PlayerName { get; }
        Task SignInAnonymouslyAsync(SignInOptions options = null);
        Task<string> UpdatePlayerNameAsync(string playerName);
        Task<string> GetPlayerNameAsync(bool autoGenerate = true);
    }

    public class SignInOptions { public bool CreateAccount { get; set; } }
}

namespace Unity.Services.Multiplayer
{
    public enum VisibilityPropertyOptions { Public, Member, Private }

    public class PlayerProperty
    {
        public PlayerProperty(string value, VisibilityPropertyOptions visibility) { Value = value; }
        public string Value { get; set; }
    }

    public interface IReadOnlyPlayer
    {
        string Id { get; }
        IReadOnlyDictionary<string, PlayerProperty> Properties { get; }
    }

    public interface ISession
    {
        string Id { get; }
        string Code { get; }
        IReadOnlyPlayer CurrentPlayer { get; }
        IReadOnlyList<IReadOnlyPlayer> Players { get; }
        IReadOnlyDictionary<string, SessionProperty> Properties { get; }
        bool IsHost { get; }
        int PlayerCount { get; }
        int AvailableSlots { get; }
        IHostSession AsHost();
        Task RefreshAsync();
        Task LeaveAsync();
    }

    public class MatchmakerOptions
    {
        public string QueueName { get; set; }
        public Dictionary<string, PlayerProperty> PlayerProperties { get; set; }
    }

    public class SessionOptions
    {
        public int MaxPlayers { get; set; }
        public Dictionary<string, PlayerProperty> PlayerProperties { get; set; }
        public SessionOptions WithRelayNetwork() => this;
    }

    public class JoinSessionOptions
    {
        public Dictionary<string, PlayerProperty> PlayerProperties { get; set; }
    }

    public class MultiplayerService
    {
        public static MultiplayerService Instance { get; } = new MultiplayerService();

        public Task<ISession> MatchmakeSessionAsync(MatchmakerOptions ticket,
                                                    SessionOptions session,
                                                    CancellationToken stop = default)
            => Task.FromResult<ISession>(null);

        public Task<IHostSession> CreateSessionAsync(SessionOptions options)
            => Task.FromResult<IHostSession>(null);

        public Task<ISession> JoinSessionByCodeAsync(string code, JoinSessionOptions options = null)
            => Task.FromResult<ISession>(null);
    }
}

// ---------------------------------------------------------------- Unity Transport
//
// Same caveat as above, with one difference worth knowing: com.unity.transport 2.7.4
// IS installed in the project, so Unity's own compiler checks RelayTransport against
// the real thing. These exist only so compile_check here can parse the file at all.

namespace Unity.Networking.Transport
{
    using Unity.Collections;

    public struct NetworkEndpoint
    {
        public static NetworkEndpoint AnyIpv4 => default;
    }

    public struct NetworkConnection : System.IEquatable<NetworkConnection>
    {
        public bool IsCreated { get; }
        public bool Equals(NetworkConnection other) => true;
        public override bool Equals(object o) => o is NetworkConnection;
        public override int GetHashCode() => 0;
        public static bool operator ==(NetworkConnection a, NetworkConnection b) => true;
        public static bool operator !=(NetworkConnection a, NetworkConnection b) => false;
    }

    public struct NetworkSettings : System.IDisposable
    {
        public void Dispose() { }
        public NetworkSettings WithRelayParameters(
            ref Unity.Networking.Transport.Relay.RelayServerData data) => this;
    }

    public static class NetworkEvent
    {
        public enum Type { Empty, Data, Connect, Disconnect }
    }

    public struct JobHandleStub { public void Complete() { } }

    public struct NetworkDriver
    {
        public static NetworkDriver Create(NetworkSettings settings) => default;

        public bool IsCreated { get; }
        public int Bind(NetworkEndpoint endpoint) => 0;
        public int Listen() => 0;
        public NetworkConnection Connect() => default;
        public NetworkConnection Accept() => default;
        public JobHandleStub ScheduleUpdate() => default;
        public JobHandleStub ScheduleFlushSend(JobHandleStub dependency = default) => default;
        public int Disconnect(NetworkConnection connection) => 0;

        public NetworkEvent.Type PopEvent(out NetworkConnection connection,
                                          out DataStreamReader reader)
        {
            connection = default;
            reader = default;
            return NetworkEvent.Type.Empty;
        }

        public int BeginSend(NetworkConnection connection, out DataStreamWriter writer)
        {
            writer = default;
            return 0;
        }

        public int EndSend(DataStreamWriter writer) => 0;
        public void Dispose() { }
    }
}

namespace Unity.Networking.Transport.Relay
{
    public struct RelayServerData { }
}

// Where Unity actually keeps them, which these stubs got wrong and the real compiler
// caught: DataStreamReader and DataStreamWriter are Collections types, not Transport
// ones. Corrected here so the next person reading the stubs is not misled the same way.
namespace Unity.Collections
{
    public struct DataStreamReader
    {
        public int Length { get; }
        public byte ReadByte() => 0;
    }

    public struct DataStreamWriter
    {
        public void WriteByte(byte value) { }
    }
}

// ------------------------------------------------- the rest of the session, and Relay

namespace Unity.Services.Multiplayer
{
    public class SessionProperty
    {
        public SessionProperty(string value, VisibilityPropertyOptions visibility) { Value = value; }
        public string Value { get; set; }
    }

    public interface IHostSession : ISession
    {
        void SetProperty(string key, SessionProperty property);
        Task SavePropertiesAsync();
    }
}

namespace Unity.Services.Relay
{
    public class RelayService
    {
        public static RelayService Instance { get; } = new RelayService();

        public Task<Models.Allocation> CreateAllocationAsync(int maxConnections)
            => Task.FromResult<Models.Allocation>(null);

        public Task<string> GetJoinCodeAsync(System.Guid allocationId)
            => Task.FromResult("");

        public Task<Models.JoinAllocation> JoinAllocationAsync(string joinCode)
            => Task.FromResult<Models.JoinAllocation>(null);
    }

    public static class AllocationUtils
    {
        public static Unity.Networking.Transport.Relay.RelayServerData ToRelayServerData(
            Models.Allocation allocation, string connectionType) => default;

        public static Unity.Networking.Transport.Relay.RelayServerData ToRelayServerData(
            Models.JoinAllocation allocation, string connectionType) => default;
    }
}

namespace Unity.Services.Relay.Models
{
    public class Allocation { public System.Guid AllocationId { get; set; } }
    public class JoinAllocation { public System.Guid AllocationId { get; set; } }
}
