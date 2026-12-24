using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BoteCustom;

// Copies and rewires the fields Unity serializes, so parts of one prefab can be rebuilt on another.
internal static class Cloner
{
	private const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

	private static IEnumerable<FieldInfo> SerializedFields(Type type)
	{
		for (; type != null && type != typeof(object) && type != typeof(MonoBehaviour) && type != typeof(ScriptableObject); type = type.BaseType)
			foreach (var field in type.GetFields(Declared))
				if (!field.IsInitOnly && !field.IsNotSerialized && (field.IsPublic || field.IsDefined(typeof(SerializeField), false)))
					yield return field;
	}

	// Copies every field that both types have under the same name.
	public static void CopyFields(object from, object to)
	{
		var target = new Dictionary<string, FieldInfo>();
		foreach (var field in SerializedFields(to.GetType())) target[field.Name] = field;
		foreach (var field in SerializedFields(from.GetType()))
			if (target.TryGetValue(field.Name, out var match) && match.FieldType.IsAssignableFrom(field.FieldType))
			{
				var value = field.GetValue(from);
				if (value is Array array && match.FieldType != field.FieldType)
				{
					var copy = Array.CreateInstance(match.FieldType.GetElementType(), array.Length);
					array.CopyTo(copy, 0);
					value = copy;
				}
				match.SetValue(to, value);
			}
	}

	public static T CopyComponent<T>(T from, GameObject to) where T : Component => (T)CopyComponent(from, to, from.GetType());

	public static Component CopyComponent(Component from, GameObject to, Type type)
	{
		var copy = to.AddComponent(type);
		CopyFields(from, copy);
		return copy;
	}

	// Replaces references using map; returns the new value of the given field, list element or struct.
	public static object Remap(object value, Type type, Func<Object, Object> map, string path)
	{
		if (value == null) return null;
		if (value is Object reference)
		{
			var mapped = map(reference);
			if (mapped is null || type.IsInstanceOfType(mapped)) return mapped;
			Plugin.Log.LogWarning($"{path}: {mapped.GetType().Name} does not fit {type.Name}, cleared");
			return null;
		}
		if (type.IsPrimitive || type.IsEnum || type == typeof(string) || value is Delegate) return value;
		if (value is IList list)
		{
			var element = type.IsArray ? type.GetElementType() : type.IsGenericType ? type.GetGenericArguments()[0] : null;
			if (element == null || element.IsPrimitive || element == typeof(string)) return value;
			for (var i = 0; i < list.Count; i++) list[i] = Remap(list[i], element, map, $"{path}[{i}]");
			return value;
		}
		if (!type.IsSerializable || type.Namespace?.StartsWith("UnityEngine") == true || type.Namespace?.StartsWith("System") == true) return value;
		RemapFields(value, map, path);
		return value;
	}

	public static void RemapFields(object owner, Func<Object, Object> map, string path)
	{
		foreach (var field in SerializedFields(owner.GetType()))
		{
			var value = field.GetValue(owner);
			if (value == null) continue;
			field.SetValue(owner, Remap(value, field.FieldType, map, $"{path}.{field.Name}"));
		}
	}
}
