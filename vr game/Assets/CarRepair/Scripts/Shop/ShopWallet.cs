using System;
using System.Collections.Generic;
using UnityEngine;

namespace CarRepair
{
    /// <summary>
    /// Out-of-the-box money for the workshop shop. The balance survives scene reloads
    /// (PlayerPrefs) so a bought tool and the money spent on it stay in sync.
    /// Edit the start balance with the PlayerPrefs key "Shop.Balance" if a different
    /// starting wallet is wanted.
    /// </summary>
    public static class ShopWallet
    {
        public const int StartingBalance = 120;
        const string Preference = "Shop.Balance";

        static int balance = StartingBalance;
        static readonly HashSet<string> owned = new HashSet<string>();

        /// <summary>Raised whenever the balance or the owned list changes.</summary>
        public static event Action Changed;

        public static int Balance => balance;
        public static bool Owns(string toolId) => owned.Contains(toolId);
        public static IEnumerable<string> Owned => owned;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void EnsureLoaded()
        {
            owned.Clear();
            Changed = null;
            balance = PlayerPrefs.GetInt(Preference, StartingBalance);
        }

        public static bool TryBuy(ShopTool tool)
        {
            if (tool == null || owned.Contains(tool.Id) || balance < tool.Price) return false;
            balance -= tool.Price;
            owned.Add(tool.Id);
            Save();
            Changed?.Invoke();
            return true;
        }

        /// <summary>Refunds the tool and returns the money. Used by "remove from shelf".</summary>
        public static bool Refund(ShopTool tool)
        {
            if (tool == null || !owned.Remove(tool.Id)) return false;
            balance += tool.Price;
            Save();
            Changed?.Invoke();
            return true;
        }

        public static void Add(int amount)
        {
            if (amount == 0) return;
            balance = Mathf.Max(0, balance + amount);
            Save();
            Changed?.Invoke();
        }

        public static void ResetAll()
        {
            balance = StartingBalance;
            owned.Clear();
            Save();
            Changed?.Invoke();
        }

        static void Save()
        {
            PlayerPrefs.SetInt(Preference, balance);
            PlayerPrefs.Save();
        }
    }
}
