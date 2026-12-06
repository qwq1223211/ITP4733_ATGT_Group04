using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace CarRepair
{
    /// <summary>Language preference and an embedded Simplified Chinese fallback for world-space TMP.</summary>
    public static class WorkshopLocale
    {
        const string Preference = "Workshop.Language";
        static TMP_FontAsset cjk;
        static bool? localeOverride;
        internal static TMP_FontAsset ChineseFont => cjk;
        public static event Action Changed;
        public static bool Chinese => localeOverride ?? (PlayerPrefs.GetInt(Preference, 0) == 1);

        public static string Tr(string en, string zh) => Chinese ? zh : en;

        internal static T WithLanguage<T>(bool chinese, Func<T> producer)
        {
            var prev = localeOverride;
            localeOverride = chinese;
            try { return producer(); }
            finally { localeOverride = prev; }
        }

        public static void SetChinese(bool chinese)
        {
            if(Chinese == chinese) return;
            PlayerPrefs.SetInt(Preference, chinese ? 1 : 0);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        public static void Apply(TextMeshPro label)
        {
            if(!label) return;
            if(!cjk)
            {
                var source=Resources.Load<Font>("WorkshopCJK");
                if(!source) return;
                cjk=TMP_FontAsset.CreateFontAsset(source,64,6,GlyphRenderMode.SDFAA,2048,2048,AtlasPopulationMode.Dynamic,true);
                if(!cjk) return;
                cjk.name="Workshop Simplified Chinese (Noto Sans CJK)";
            }
            var font=label.font ? label.font : TMP_Settings.defaultFontAsset;
            if(!font) return;
            var fallbacks=font.fallbackFontAssetTable;
            if(fallbacks==null) font.fallbackFontAssetTable=fallbacks=new List<TMP_FontAsset>();
            fallbacks.RemoveAll(asset=>!asset);
            if(!fallbacks.Contains(cjk)) fallbacks.Add(cjk);
            // Assigning label.font on an inactive TMP before its Awake() runs crashes TextMeshPro.LoadFontAsset().
            // Once activated, TMP automatically loads TMP_Settings.defaultFontAsset which now contains the CJK fallback.
            if(!label.font && label.gameObject.activeInHierarchy) label.font=font;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetListeners()
        {
            Changed=null;
            localeOverride=null;
        }
    }
}
