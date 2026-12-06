using System;
using UnityEngine;

namespace CarRepair
{
    /// <summary>Persistent user preferences shared across the Start Screen and in-workshop gameplay.</summary>
    public static class WorkshopSettings
    {
        const string KeySmoothTurn = "Workshop.SmoothTurn";
        const string KeyNaturalDrop = "Workshop.NaturalDropTools";
        const string KeyLeftHanded = "Workshop.LeftHanded";
        const string KeyBeltFront = "Workshop.BeltFront";
        const string KeyBeltHeight = "Workshop.BeltHeight";
        const string KeyToggleGrab = "Workshop.ToggleGrab";
        const string KeyHaptics = "Workshop.Haptics";
        const string KeySound = "Workshop.SoundEnabled";
        const string KeyTips = "Workshop.Tips";

        public static event Action Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetEvents() => Changed = null;

        public static bool SmoothTurn
        {
            get => PlayerPrefs.GetInt(KeySmoothTurn, 0) == 1;
            set { SetBool(KeySmoothTurn, value); }
        }

        public static bool NaturalDropTools
        {
            get => PlayerPrefs.GetInt(KeyNaturalDrop, 1) == 1;
            set { SetBool(KeyNaturalDrop, value); }
        }

        public static bool LeftHanded
        {
            get => PlayerPrefs.GetInt(KeyLeftHanded, 0) == 1;
            set { SetBool(KeyLeftHanded, value); }
        }

        public static bool BeltFront
        {
            get => PlayerPrefs.GetInt(KeyBeltFront, 0) == 1;
            set { SetBool(KeyBeltFront, value); }
        }

        public static float BeltHeight
        {
            get => Mathf.Clamp(PlayerPrefs.GetFloat(KeyBeltHeight, 0f), 0f, 0.24f);
            set
            {
                float clamped = Mathf.Clamp(value, 0f, 0.24f);
                PlayerPrefs.SetFloat(KeyBeltHeight, clamped);
                PlayerPrefs.Save();
                Changed?.Invoke();
            }
        }

        public static bool ToggleGrab
        {
            get => PlayerPrefs.GetInt(KeyToggleGrab, 0) == 1;
            set { SetBool(KeyToggleGrab, value); }
        }

        public static bool Haptics
        {
            get => PlayerPrefs.GetInt(KeyHaptics, 1) == 1;
            set { SetBool(KeyHaptics, value); }
        }

        public static bool SoundEnabled
        {
            get => PlayerPrefs.GetInt(KeySound, 1) == 1;
            set
            {
                SetBool(KeySound, value);
                WorkshopAtmosphere.SoundEnabled = value;
            }
        }

        public static bool Tips
        {
            get => PlayerPrefs.GetInt(KeyTips, 1) == 1;
            set { SetBool(KeyTips, value); }
        }

        static void SetBool(string key, bool value)
        {
            PlayerPrefs.SetInt(key, value ? 1 : 0);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        public static void ApplyToPlayer(WorkshopPlayer player)
        {
            if (!player) return;
            player.SmoothTurn = SmoothTurn;
            player.NaturalDropTools = NaturalDropTools;
            player.LeftHanded = LeftHanded;
            player.BeltFront = BeltFront;
            player.BeltHeight = BeltHeight;
            player.ToggleGrab = ToggleGrab;
            player.Haptics = Haptics;
            WorkshopAtmosphere.SoundEnabled = SoundEnabled;
        }

        public static void SyncFromPlayer(WorkshopPlayer player)
        {
            if (!player) return;
            PlayerPrefs.SetInt(KeySmoothTurn, player.SmoothTurn ? 1 : 0);
            PlayerPrefs.SetInt(KeyNaturalDrop, player.NaturalDropTools ? 1 : 0);
            PlayerPrefs.SetInt(KeyLeftHanded, player.LeftHanded ? 1 : 0);
            PlayerPrefs.SetInt(KeyBeltFront, player.BeltFront ? 1 : 0);
            PlayerPrefs.SetFloat(KeyBeltHeight, Mathf.Clamp(player.BeltHeight, 0f, 0.24f));
            PlayerPrefs.SetInt(KeyToggleGrab, player.ToggleGrab ? 1 : 0);
            PlayerPrefs.SetInt(KeyHaptics, player.Haptics ? 1 : 0);
            PlayerPrefs.SetInt(KeySound, WorkshopAtmosphere.SoundEnabled ? 1 : 0);
            PlayerPrefs.Save();
        }
    }
}
