using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Sandbox.Core;
using UnityEngine;

namespace Sandbox.SaveSystem
{
    [DisallowMultipleComponent]
    public sealed class SaveManager : MonoBehaviour
    {
        private const int SaveVersion = 1;
        private readonly JsonLoadSettings jsonSettings = new JsonLoadSettings
        {
            DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
        };

        public string SavePath => Path.Combine(Application.persistentDataPath, "sandbox_save.json");
        public string LastMessage { get; private set; } = "No save or load yet.";

        public bool Save()
        {
            string path = SavePath;
            string temporaryPath = path + ".tmp";
            try
            {
                var states = new JObject();
                foreach (var entry in FindSaveables())
                    states.Add(entry.Key, JToken.Parse(entry.Value.CaptureStateJson(), jsonSettings));

                var document = new JObject { ["version"] = SaveVersion, ["states"] = states };
                Directory.CreateDirectory(Application.persistentDataPath);
                File.WriteAllText(temporaryPath, document.ToString(Formatting.Indented));
                if (File.Exists(path))
                    File.Replace(temporaryPath, path, null);
                else
                    File.Move(temporaryPath, path);

                LastMessage = "Saved sandbox_save.json";
                return true;
            }
            catch (Exception error)
            {
                LastMessage = $"Save failed: {error.Message}";
                return false;
            }
            finally
            {
                try { File.Delete(temporaryPath); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        public bool Load()
        {
            var pending = new List<(ISaveable Target, string Before, string After)>();
            int appliedIndex = -1;
            try
            {
                if (!File.Exists(SavePath))
                {
                    LastMessage = "No sandbox save found.";
                    return false;
                }

                JObject document = JObject.Parse(File.ReadAllText(SavePath), jsonSettings);
                if (document["version"]?.Type != JTokenType.Integer || (int)document["version"] != SaveVersion ||
                    !(document["states"] is JObject states))
                    throw new InvalidDataException("Unsupported sandbox save format.");

                foreach (var entry in FindSaveables())
                {
                    if (states.TryGetValue(entry.Key, out JToken data))
                        pending.Add((entry.Value, entry.Value.CaptureStateJson(), data.ToString(Formatting.None)));
                }

                if (pending.Count == 0)
                    throw new InvalidDataException("The save has no matching scene data.");

                for (int i = 0; i < pending.Count; i++)
                {
                    appliedIndex = i;
                    pending[i].Target.RestoreStateJson(pending[i].After);
                }

                LastMessage = "Loaded sandbox_save.json";
                return true;
            }
            catch (Exception error)
            {
                bool rollbackFailed = false;
                for (int i = appliedIndex; i >= 0; i--)
                {
                    try { pending[i].Target.RestoreStateJson(pending[i].Before); }
                    catch (Exception) { rollbackFailed = true; }
                }

                LastMessage = rollbackFailed ? $"Load and rollback failed: {error.Message}" : $"Load failed: {error.Message}";
                return false;
            }
        }

        private SortedDictionary<string, ISaveable> FindSaveables()
        {
            var results = new SortedDictionary<string, ISaveable>(StringComparer.Ordinal);
            var behaviours = new List<MonoBehaviour>();
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            {
                root.GetComponentsInChildren(true, behaviours);
                foreach (MonoBehaviour behaviour in behaviours)
                {
                    if (behaviour == null || !(behaviour is ISaveable saveable))
                        continue;

                    string key = saveable.SaveKey;
                    if (string.IsNullOrWhiteSpace(key) || results.ContainsKey(key))
                        throw new InvalidDataException($"Missing or duplicate save key: '{key}'.");
                    results.Add(key, saveable);
                }
            }

            return results;
        }
    }
}
