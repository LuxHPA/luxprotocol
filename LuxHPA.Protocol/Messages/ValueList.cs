// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Collections;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace LuxHPA.Protocol.Messages;

/// <summary>
/// A read-only list that equals another list with the same items in the same order, so that the records holding it
/// compare by content. It travels in JSON as an array.
/// </summary>
/// <typeparam name="T">The item type</typeparam>
[CollectionBuilder(typeof(ValueList), nameof(ValueList.Create))]
[JsonConverter(typeof(ValueListConverterFactory))]
public sealed class ValueList<T> : IReadOnlyList<T>, IEquatable<ValueList<T>>, IJsonWritable
{
    #region Fields

    /// <summary>
    /// The items, in order, owned by the list
    /// </summary>
    private readonly T[] _items;

    #endregion

    #region Constructor

    /// <summary>
    /// Wraps an array the list takes ownership of
    /// </summary>
    /// <param name="items">The items, in order</param>
    internal ValueList(T[] items)
    {
        this._items = items;
    }

    #endregion

    #region Public methods

    /// <summary>Compares the items in order</summary>
    /// <param name="other">The other list</param>
    /// <returns>Whether both lists hold equal items in the same order</returns>
    public bool Equals(ValueList<T>? other) =>
        other is not null && this._items.AsSpan().SequenceEqual(other._items, EqualityComparer<T>.Default);

    /// <inheritdoc />
    public override bool Equals(object? obj) => this.Equals(obj as ValueList<T>);

    /// <summary>A hash of the items in order</summary>
    /// <returns>The hash</returns>
    public override int GetHashCode()
    {
        HashCode hash = new HashCode();
        foreach (T item in this._items)
            hash.Add(item);

        return hash.ToHashCode();
    }

    /// <summary>The items as a span</summary>
    /// <returns>A read-only view of the items</returns>
    public ReadOnlySpan<T> AsSpan() => this._items;

    /// <summary>An enumerator over the items that allocates nothing</summary>
    /// <returns>The enumerator</returns>
    public ReadOnlySpan<T>.Enumerator GetEnumerator() => this.AsSpan().GetEnumerator();

    #endregion

    #region Private methods

    /// <inheritdoc />
    IEnumerator<T> IEnumerable<T>.GetEnumerator() => ((IEnumerable<T>)this._items).GetEnumerator();

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => this._items.GetEnumerator();

    /// <summary>Writes the items as a JSON array</summary>
    /// <param name="writer">The writer</param>
    void IJsonWritable.Write(Utf8JsonWriter writer)
    {
        writer.WriteStartArray();
        foreach (T item in this._items)
        {
            if (typeof(T) == typeof(uint))
            {
                writer.WriteNumberValue(Unsafe.As<T, uint>(ref Unsafe.AsRef(in item)));
            }
            else
            {
                ((IJsonWritable)item!).Write(writer);
            }
        }

        writer.WriteEndArray();
    }

    #endregion

    #region Properties

    /// <summary>The number of items</summary>
    public int Count => this._items.Length;

    /// <summary>The item at <paramref name="index"/></summary>
    /// <param name="index">The position of the item</param>
    public T this[int index] => this._items[index];

    #endregion
}

/// <summary>
/// Creates <see cref="ValueList{T}"/> instances
/// </summary>
public static class ValueList
{
    /// <summary>A list with a copy of <paramref name="items"/></summary>
    /// <param name="items">The items, in order</param>
    /// <typeparam name="T">The item type</typeparam>
    /// <returns>The list</returns>
    public static ValueList<T> Create<T>(ReadOnlySpan<T> items) => new ValueList<T>(items.ToArray());
}

/// <summary>
/// Reads a <see cref="ValueList{T}"/> from a JSON array of non-null items
/// </summary>
public sealed class ValueListConverterFactory : JsonConverterFactory
{
    /// <inheritdoc />
    public override bool CanConvert(Type typeToConvert) =>
        typeToConvert.IsGenericType && typeToConvert.GetGenericTypeDefinition() == typeof(ValueList<>);

    /// <inheritdoc />
    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(
            typeof(Converter<>).MakeGenericType(typeToConvert.GetGenericArguments()[0]))!;

    /// <summary>
    /// Reads and writes the list of one item type
    /// </summary>
    /// <typeparam name="T">The item type</typeparam>
    private sealed class Converter<T> : JsonConverter<ValueList<T>>
    {
        /// <inheritdoc />
        public override ValueList<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartArray)
                throw new JsonException("expected an array");

            JsonTypeInfo<T> itemType = (JsonTypeInfo<T>)options.GetTypeInfo(typeof(T));
            List<T> items = new List<T>();
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                T? item = JsonSerializer.Deserialize(ref reader, itemType);
                if (item is null)
                    throw new JsonException("null item");

                items.Add(item);
            }

            return new ValueList<T>([.. items]);
        }

        /// <inheritdoc />
        public override void Write(Utf8JsonWriter writer, ValueList<T> value, JsonSerializerOptions options) =>
            ((IJsonWritable)value).Write(writer);
    }
}
