using System;

namespace Y4NGZCore.Saves
{
    /// <summary>
    /// Vanilla's current ES3 save file and guarded reads and writes into it. The name is
    /// <c>GameNetworkManager.currentSaveFileName</c>, which on a client is that player's own solo
    /// slot, so a caller that writes host state checks authority first. Each caller keeps its own
    /// answer for "no save" and its own failure line; keys and file names pass through unchanged.
    /// </summary>
    internal static class SaveFiles
    {
        /// <summary>The current save file name, or null when there is no network manager or the name is null or empty.</summary>
        internal static string CurrentSaveName()
        {
            string name = GameNetworkManager.Instance?.currentSaveFileName;
            return string.IsNullOrEmpty(name) ? null : name;
        }

        /// <summary>
        /// Reads <paramref name="key"/> from <paramref name="saveName"/>, or
        /// <paramref name="defaultValue"/> when the key is absent. When ES3 throws: false,
        /// <paramref name="defaultValue"/> and the exception.
        /// </summary>
        internal static bool TryLoad<T>(string key, string saveName, T defaultValue, out T value, out Exception error)
        {
            try
            {
                value = ES3.Load<T>(key, saveName, defaultValue);
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                value = defaultValue;
                error = ex;
                return false;
            }
        }

        /// <summary>Writes <paramref name="value"/> under <paramref name="key"/> in <paramref name="saveName"/>. When ES3 throws: false and the exception.</summary>
        internal static bool TrySave<T>(string key, T value, string saveName, out Exception error)
        {
            try
            {
                ES3.Save<T>(key, value, saveName);
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                error = ex;
                return false;
            }
        }
    }
}
