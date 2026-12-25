using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using CorePublic.Managers;
using UnityEngine;

namespace CorePublic.ScriptableObjects
{
    /// <summary>Access to a GlobalSO's instance when its type is only known at runtime (windows, debug pages).</summary>
    public interface IGlobalSO
    {
        /// <summary>The same as the class's static Instance: in Play it loads remote values on first use.</summary>
        ScriptableObject Current { get; }
    }

    /// <summary>
    ///     The serialized fields of a settings asset and their remote config keys. Every field has the key
    ///     "Class_field" (EnemySettings_guardHits), which only has to exist in remote config when it is needed.
    /// </summary>
    public static class SettingsFields
    {
        /// <summary>The class's top-level serialized fields, in the order they are declared.</summary>
        public static List<FieldInfo> Of(Type type)
        {
            var fields = new List<FieldInfo>();
            for (var t = type; t != null && t != typeof(ScriptableObject); t = t.BaseType)
            {
                var own = t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                fields.InsertRange(0, Array.FindAll(own, IsSerialized));
            }

            return fields;
        }

        public static string RemoteKey(Type type, string fieldName) => RemotePrefix(type) + fieldName;

        /// <summary>False for references to assets: those can't come from remote config.</summary>
        public static bool CanBeRemote(FieldInfo field) => !typeof(UnityEngine.Object).IsAssignableFrom(field.FieldType);

        /// <summary>True when this field of the running game's settings has a value from remote config.</summary>
        public static bool IsRemote(ScriptableObject asset, ScriptableObject current, FieldInfo field)
        {
            if (asset == current || !current) return false;
            var remote = RemoteConfig.Instance;
            if (CanBeRemote(field) && remote && remote.HasKey(RemoteKey(asset.GetType(), field.Name))) return true;
            return Format(field.GetValue(asset)) != Format(field.GetValue(current));
        }

        /// <summary>A field's value as short text.</summary>
        public static string Format(object value)
        {
            switch (value)
            {
                case null: return "none";
                case string text: return text;
                case UnityEngine.Object obj: return obj ? obj.name : "none";
                case ICollection list: return $"{list.Count} items";
                case IFormattable number: return number.ToString(null, CultureInfo.InvariantCulture);
                default: return value.ToString();
            }
        }

        internal static string RemotePrefix(Type type) => type.Name + "_";

        /// <summary>Writes a field's remote value into target. False (and a warning) when the value has the wrong type.</summary>
        internal static bool ApplyRemote(RemoteConfig remote, string key, FieldInfo field, ScriptableObject target)
        {
            try
            {
                if (TryRead(remote, key, field, target)) return true;
                Debug.LogWarning($"Remote config: the value of {key} is not a {field.FieldType.Name}. The asset's value is used.");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Remote config: could not read {key} ({field.FieldType.Name}): {e.Message}. The asset's value is used.");
            }

            return false;
        }

        // RemoteConfig returns the default when a value has the wrong type. Asking with two defaults tells that apart
        // from a real value.
        private static bool TryRead(RemoteConfig remote, string key, FieldInfo field, ScriptableObject target)
        {
            var type = field.FieldType;
            if (type == typeof(bool))
            {
                var value = remote.GetBool(key, true);
                if (value != remote.GetBool(key, false)) return false;
                field.SetValue(target, value);
                return true;
            }

            if (type == typeof(int) || type.IsEnum)
            {
                var value = remote.GetInt(key, 0);
                if (value != remote.GetInt(key, 1)) return false;
                field.SetValue(target, type.IsEnum ? Enum.ToObject(type, value) : value);
                return true;
            }

            if (type == typeof(float) || type == typeof(double))
            {
                var value = remote.GetFloat(key, 0f);
                if (!value.Equals(remote.GetFloat(key, 1f))) return false;
                field.SetValue(target, type == typeof(double) ? (object)(double)value : value);
                return true;
            }

            if (type == typeof(string))
            {
                field.SetValue(target, remote.GetString(key));
                return true;
            }

            // Vectors, lists, structs: the value is JSON.
            JsonUtility.FromJsonOverwrite($"{{\"{field.Name}\":{remote.GetJson(key)}}}", target);
            return true;
        }

        private static bool IsSerialized(FieldInfo field)
        {
            if (field.IsInitOnly || field.IsNotSerialized) return false;
            if (field.IsDefined(typeof(HideInInspector), false)) return false;
            return field.IsPublic || field.IsDefined(typeof(SerializeField), false);
        }
    }
}
