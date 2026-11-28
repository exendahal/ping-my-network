using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using PingMyNetwork.Models;

namespace PingMyNetwork.Implementation
{
    /// <summary>
    /// Saves remembered networks and their devices as JSON files.
    /// </summary>
    /// <remarks>
    /// Only devices.json is backed up (Android Auto Backup, iCloud key-value store);
    /// devices.local.json stays on the device.
    /// </remarks>
    public sealed class DeviceStore
    {
        #region Variables

        /// <summary>
        /// Own networks; backed up.
        /// </summary>
        private const string FILE_NAME = "devices.json";

        /// <summary>
        /// Guest and undecided networks; also named in the Android backup rules.
        /// </summary>
        private const string LOCAL_FILE_NAME = "devices.local.json";

        /// <summary>
        /// Key of the iCloud copy.
        /// </summary>
        private const string CLOUD_KEY = "devices";

        /// <summary>
        /// iCloud key-value store limit per value.
        /// </summary>
        private const int CLOUD_MAX_BYTES = 1_000_000;

#if DEBUG
        // Demo devices use separate files.
        private readonly string _Path = Path.Combine(FileSystem.AppDataDirectory, DemoWifiService.IsOn ? "demo.devices.json" : FILE_NAME);
        private readonly string _LocalPath = Path.Combine(FileSystem.AppDataDirectory, DemoWifiService.IsOn ? "demo.devices.local.json" : LOCAL_FILE_NAME);
#else
        private readonly string _Path = Path.Combine(FileSystem.AppDataDirectory, FILE_NAME);
        private readonly string _LocalPath = Path.Combine(FileSystem.AppDataDirectory, LOCAL_FILE_NAME);
#endif
        private readonly SemaphoreSlim _WriteGate = new(1, 1);
        private readonly ILogger<DeviceStore> _Logger;

        /// <summary>
        /// Whether own networks exist; until then an empty list is not sent to iCloud, so a late sync isn't wiped.
        /// </summary>
        private bool _HasOwnNetworks;

        #endregion

        #region Constructor

        /// <summary>
        /// Creates the store.
        /// </summary>
        /// <param name="logger">The logger.</param>
        public DeviceStore(ILogger<DeviceStore> logger)
        {
            _Logger = logger;

#if IOS || MACCATALYST
            // On a new install iCloud often syncs after the app has started.
            Foundation.NSNotificationCenter.DefaultCenter.AddObserver(
                Foundation.NSUbiquitousKeyValueStore.DidChangeExternallyNotification,
                notification => _ = RestoreLateCloudCopyAsync(),
                Foundation.NSUbiquitousKeyValueStore.DefaultStore);
#endif
        }

        #endregion

        #region Events

        /// <summary>
        /// Raised on any thread when iCloud restores networks after startup.
        /// </summary>
        public event EventHandler<List<NetworkRecord>>? CloudRestored;

        #endregion

        #region Methods

        /// <summary>
        /// Reads every remembered network.
        /// </summary>
        /// <returns>The networks, or an empty list when there are no files or they cannot be read.</returns>
        public async Task<List<NetworkRecord>> LoadAsync()
        {
            if (!File.Exists(_Path) && (ReadCloudCopy() is byte[] restored))
            {
                await WriteAsync(_Path, restored);
            }

            List<NetworkRecord> mine = await ReadAsync(_Path);

            _HasOwnNetworks = mine.Count > 0;

            return [.. mine, .. await ReadAsync(_LocalPath)];
        }

        /// <summary>
        /// Serializes networks to JSON.
        /// </summary>
        /// <param name="networks">The networks to save; not modified.</param>
        /// <returns>The JSON bytes.</returns>
        public byte[] Serialize(List<NetworkRecord> networks)
        {
            return JsonSerializer.SerializeToUtf8Bytes(networks, DeviceStoreJsonContext.Default.ListNetworkRecord);
        }

        /// <summary>
        /// Writes both files and the iCloud copy.
        /// </summary>
        /// <param name="mine">Own networks, from <see cref="Serialize"/>.</param>
        /// <param name="others">Guest and undecided networks, from <see cref="Serialize"/>.</param>
        /// <param name="hasMine">Whether <paramref name="mine"/> holds any network.</param>
        /// <returns>A task that completes when the files are written.</returns>
        public async Task SaveAsync(byte[] mine, byte[] others, bool hasMine)
        {
            await _WriteGate.WaitAsync();

            try
            {
                if (await WriteAsync(_Path, mine) && (hasMine || _HasOwnNetworks))
                {
                    WriteCloudCopy(mine);
                }

                _HasOwnNetworks |= hasMine;

                if (await WriteAsync(_LocalPath, others))
                {
                    ExcludeFromBackup(_LocalPath);
                }
            }
            finally
            {
                _WriteGate.Release();
            }
        }

        /// <summary>
        /// Restores a late iCloud copy when there are no own networks yet.
        /// </summary>
        /// <returns>A task that completes once done.</returns>
        private async Task RestoreLateCloudCopyAsync()
        {
            if (_HasOwnNetworks || (ReadCloudCopy() is not byte[] cloud))
            {
                return;
            }

            List<NetworkRecord> restored;

            try
            {
                restored = JsonSerializer.Deserialize(cloud, DeviceStoreJsonContext.Default.ListNetworkRecord) ?? [];
            }
            catch (JsonException exception)
            {
                _Logger.LogError(exception, "The iCloud copy of the networks could not be read.");
                return;
            }

            if (restored.Count == 0)
            {
                return;
            }

            await _WriteGate.WaitAsync();

            try
            {
                await WriteAsync(_Path, cloud);
                _HasOwnNetworks = true;
            }
            finally
            {
                _WriteGate.Release();
            }

            CloudRestored?.Invoke(this, restored);
        }

        /// <summary>
        /// Reads one file.
        /// </summary>
        /// <param name="path">The file.</param>
        /// <returns>Its networks, or none when it is missing or cannot be read.</returns>
        private async Task<List<NetworkRecord>> ReadAsync(string path)
        {
            if (!File.Exists(path))
            {
                return [];
            }

            try
            {
                await using FileStream stream = File.OpenRead(path);

                return await JsonSerializer.DeserializeAsync(stream, DeviceStoreJsonContext.Default.ListNetworkRecord) ?? [];
            }
            catch (Exception exception) when (exception is IOException or JsonException)
            {
                _Logger.LogError(exception, "Could not read {Path}; starting without its networks.", path);
                TryMoveAside(path);

                return [];
            }
        }

        /// <summary>
        /// Writes one file atomically.
        /// </summary>
        /// <param name="path">The file.</param>
        /// <param name="json">Its contents.</param>
        /// <returns>True once written.</returns>
        private async Task<bool> WriteAsync(string path, byte[] json)
        {
            string temporary = $"{path}.tmp";

            try
            {
                await File.WriteAllBytesAsync(temporary, json);
                File.Move(temporary, path, overwrite: true);

                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _Logger.LogError(exception, "Could not save {Path}.", path);

                return false;
            }
        }

        /// <summary>
        /// Excludes a file from the iOS and Mac device backup.
        /// </summary>
        /// <param name="path">The file.</param>
        private static void ExcludeFromBackup(string path)
        {
#if IOS || MACCATALYST
            Foundation.NSUrl.FromFilename(path).SetResource(
                Foundation.NSUrl.IsExcludedFromBackupKey,
                Foundation.NSNumber.FromBoolean(true),
                out _);
#endif
        }

        /// <summary>
        /// Reads the iCloud copy, on iOS and Mac.
        /// </summary>
        /// <returns>The file's contents, or null when there is none.</returns>
        private static byte[]? ReadCloudCopy()
        {
#if IOS || MACCATALYST
            Foundation.NSUbiquitousKeyValueStore cloud = Foundation.NSUbiquitousKeyValueStore.DefaultStore;

            cloud.Synchronize();

            return cloud.GetData(CLOUD_KEY)?.ToArray();
#else
            return null;
#endif
        }

        /// <summary>
        /// Writes the iCloud copy, on iOS and Mac.
        /// </summary>
        /// <param name="json">The file's contents.</param>
        private static void WriteCloudCopy(byte[] json)
        {
#if IOS || MACCATALYST
            if (json.Length > CLOUD_MAX_BYTES)
            {
                return;
            }

            Foundation.NSUbiquitousKeyValueStore cloud = Foundation.NSUbiquitousKeyValueStore.DefaultStore;

            cloud.SetData(CLOUD_KEY, Foundation.NSData.FromArray(json));
            cloud.Synchronize();
#endif
        }

        /// <summary>
        /// Renames an unreadable file so the next save does not overwrite it.
        /// </summary>
        /// <param name="path">The file.</param>
        private static void TryMoveAside(string path)
        {
            try
            {
                File.Move(path, $"{path}.{DateTime.Now:yyyyMMddHHmmss}.bad", overwrite: true);
            }
            catch (IOException)
            {
                // The next save replaces it.
            }
        }

        #endregion
    }

    /// <summary>
    /// Source-generated JSON metadata for trimming and AOT.
    /// </summary>
    [JsonSourceGenerationOptions(WriteIndented = false, UseStringEnumConverter = true)]
    [JsonSerializable(typeof(List<NetworkRecord>))]
    [JsonSerializable(typeof(List<SignalSpot>))]
    internal sealed partial class DeviceStoreJsonContext : JsonSerializerContext
    {
    }
}
