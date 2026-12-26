using System;
using UnityEngine;

namespace MobGames
{
    internal static class Store
    {
        internal static string Referrer(string placement) => Uri.EscapeDataString(
            "utm_source=" + Application.identifier + "&utm_medium=more_games&utm_campaign=" + placement);

        internal static bool CanOpen(string id) => Launch(id, null);
        internal static bool TryLaunch(string id, string placement) => Launch(id, placement ?? "more_games");

        // Only launch explicit packages from the validated catalog. No remote intent URLs.
        static bool Launch(string id, string placement)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var pm = activity.Call<AndroidJavaObject>("getPackageManager");
                using var installed = pm.Call<AndroidJavaObject>("getLaunchIntentForPackage",id);
                if (placement == null) return installed != null;
                if (installed != null)
                {
                    activity.Call("startActivity",installed);
                    return true;
                }
                if (Application.internetReachability == NetworkReachability.NotReachable) return false;
                using var uriClass = new AndroidJavaClass("android.net.Uri");
                using var uri = uriClass.CallStatic<AndroidJavaObject>("parse","market://details?id="+id+"&referrer="+Referrer(placement));
                using var intent = new AndroidJavaObject("android.content.Intent","android.intent.action.VIEW",uri);
                using var explicitIntent = intent.Call<AndroidJavaObject>("setPackage","com.android.vending");
                activity.Call("startActivity",explicitIntent);
                return true;
            }
            catch (AndroidJavaException) { return false; }
#else
            return false;
#endif
        }
    }
}
