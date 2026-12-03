using System;
using UnityEngine;

namespace GulagRunners.Meta
{
    /// <summary>
    /// Where real money is taken. The game only ever asks this, so the day Unity IAP (or any
    /// store) is wired in, it is one class implementing it and one line setting
    /// <see cref="Store.Current"/> -- nothing in the shop or the save changes.
    /// </summary>
    public interface IStore
    {
        /// <summary>Can anything be bought right now.</summary>
        bool Ready { get; }

        /// <summary>The store's own price string ("$4.99", "199,99 ₴"), or null if it has none.</summary>
        string PriceOf(string productId);

        /// <summary>Starts a purchase. done(true, "") once the money is taken.</summary>
        void Buy(string productId, Action<bool, string> done);
    }

    /// <summary>
    /// Until a real store is connected: in the editor and development builds a purchase simply
    /// succeeds, so the whole flow can be played; in a release build it refuses, and says why,
    /// rather than giving crystals away.
    /// </summary>
    public sealed class DevStore : IStore
    {
        public bool Ready => Application.isEditor || Debug.isDebugBuild;

        public string PriceOf(string productId) => null;

        public void Buy(string productId, Action<bool, string> done)
        {
            if (Ready) done?.Invoke(true, "");
            else done?.Invoke(false, "The store is not connected yet.");
        }
    }

    public static class Store
    {
        static IStore _current;

        public static IStore Current
        {
            get => _current ??= new DevStore();
            set => _current = value;
        }
    }
}
