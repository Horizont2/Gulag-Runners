using System;
using System.Threading;
using System.Threading.Tasks;
using Unity.Networking.Transport.Relay;
using Unity.Services.Multiplayer;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;

namespace GulagRunners.Net
{
    /// <summary>
    /// Coordinates Unity Relay allocation and join-code exchange over a matched UGS session.
    /// </summary>
    public static class RelayHandshake
    {
        public const string JoinKey = "relay-join";
        const string Protocol = "udp";

        public const float DefaultBudget = 18f;

        const float MinPatience = 3f;
        const float MaxPatience = 20f;
        const int Attempts = 3;

        public struct Opened
        {
            public bool Ok;
            public RelayServerData Relay;
            public string Said;
            public bool Host;
        }

        public static async Task<Opened> Open(ISession session, CancellationToken stop,
                                              float budgetSeconds = DefaultBudget)
        {
            if (session == null)
                return new Opened { Ok = false, Said = "no active session", Host = false };

            bool host = session.IsHost;
            float patience = Mathf.Clamp(budgetSeconds / Attempts, MinPatience, MaxPatience);

            try
            {
                bool asHost = host;
                Opened last = new Opened { Ok = false, Said = "nothing attempted" };
                string first = null;

                for (int attempt = 0; attempt < Attempts; attempt++)
                {
                    last = await Try(session, asHost, patience, stop);
                    if (last.Ok)
                    {
                        if (attempt > 0)
                            Debug.LogWarning(
                                $"relay: the session called this device the " +
                                $"{(host ? "host" : "guest")} and that did not work " +
                                $"({first}); opened it as the {(asHost ? "host" : "guest")} " +
                                $"on attempt {attempt + 1}.");
                        last.Host = asHost;
                        return last;
                    }

                    if (stop.IsCancellationRequested) break;
                    first ??= last.Said;
                    asHost = !asHost;
                }

                last.Said = first == last.Said ? last.Said : $"{first}; then: {last.Said}";
                last.Host = host;
                return last;
            }
            catch (OperationCanceledException)
            {
                return new Opened { Ok = false, Said = "cancelled", Host = host };
            }
            catch (Exception e)
            {
                Debug.LogWarning($"relay handshake failed -- {e.Message}\n" +
                                 "Relay has to be enabled on the dashboard, and the " +
                                 "device has to be signed in.");
                return new Opened { Ok = false, Said = e.Message, Host = host };
            }
        }

        static async Task<Opened> Try(ISession session, bool asHost, float patience,
                                      CancellationToken stop)
        {
            try
            {
                return asHost ? await Allocate(session, stop)
                              : await Join(session, patience, stop);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception e)
            {
                return new Opened { Ok = false, Said = e.Message };
            }
        }

        static async Task<Opened> Allocate(ISession session, CancellationToken stop)
        {
            Allocation made = await RelayService.Instance.CreateAllocationAsync(1);
            string code = await RelayService.Instance.GetJoinCodeAsync(made.AllocationId);
            if (stop.IsCancellationRequested) return Gave("cancelled");

            IHostSession owner = session.AsHost();
            owner.SetProperty(JoinKey,
                              new SessionProperty(code, VisibilityPropertyOptions.Member));
            await owner.SavePropertiesAsync();

            return new Opened
            {
                Ok = true,
                Relay = AllocationUtils.ToRelayServerData(made, Protocol),
                Said = $"hosting relay {code}",
            };
        }

        static async Task<Opened> Join(ISession session, float patience,
                                       CancellationToken stop)
        {
            string code = await WaitForCode(session, patience, stop);
            if (string.IsNullOrEmpty(code))
                return Gave("the other player never opened a relay");

            JoinAllocation joined = await RelayService.Instance.JoinAllocationAsync(code);
            return new Opened
            {
                Ok = true,
                Relay = AllocationUtils.ToRelayServerData(joined, Protocol),
                Said = $"joined relay {code}",
            };
        }

        static async Task<string> WaitForCode(ISession session, float patience,
                                              CancellationToken stop)
        {
            float waited = 0f;
            while (true)
            {
                if (stop.IsCancellationRequested) return null;

                if (TryReadJoinCode(session, out string code))
                    return code;

                if (waited >= patience) return null;

                await Task.Delay(500, stop);
                waited += 0.5f;

                if (stop.IsCancellationRequested) return null;

                try { await session.RefreshAsync(); } catch (Exception) { }
            }
        }

        static bool TryReadJoinCode(ISession session, out string code)
        {
            code = null;
            if (session == null || session.Properties == null) return false;
            if (!session.Properties.TryGetValue(JoinKey, out SessionProperty said)) return false;
            if (said == null || string.IsNullOrEmpty(said.Value)) return false;
            code = said.Value;
            return true;
        }

        static Opened Gave(string said) => new Opened { Ok = false, Said = said };
    }
}