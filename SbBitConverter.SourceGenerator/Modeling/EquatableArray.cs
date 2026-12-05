using System;
using System.Collections.Generic;
using System.Collections;
using System.Collections.Immutable;

namespace SbBitConverter.SourceGenerator.Modeling;

/// <summary>序列可比较的不可变数组包装。</summary>
/// <remarks><see cref="ImmutableArray{T}" /> 默认按同一底层数组引用比较，直接放进 record 会让增量缓存永不命中；增量生成器缓存键要求值相等语义，故用该类型包裹集合成员。</remarks>
internal readonly struct EquatableArray<T> : IEquatable<EquatableArray<T>>, IReadOnlyList<T>
  where T : IEquatable<T>
{
  public static readonly EquatableArray<T> Empty = new(ImmutableArray<T>.Empty);

  private readonly ImmutableArray<T> _array;

  public EquatableArray(ImmutableArray<T> array)
  {
    _array = array;
  }

  private ImmutableArray<T> Values => _array.IsDefault ? ImmutableArray<T>.Empty : _array;

  public int Count => Values.Length;

  public T this[int index] => Values[index];

  public bool Equals(EquatableArray<T> other)
  {
    var left = Values;
    var right = other.Values;
    if (left.Length != right.Length)
    {
      return false;
    }

    for (var i = 0; i < left.Length; i++)
    {
      if (!left[i].Equals(right[i]))
      {
        return false;
      }
    }

    return true;
  }

  public override bool Equals(object? obj) => obj is EquatableArray<T> other && Equals(other);

  public override int GetHashCode()
  {
    unchecked
    {
      var hash = 17;
      foreach (var item in Values)
      {
        hash = hash * 31 + item.GetHashCode();
      }

      return hash;
    }
  }

  public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)Values).GetEnumerator();

  IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

  public static bool operator ==(EquatableArray<T> left, EquatableArray<T> right) => left.Equals(right);

  public static bool operator !=(EquatableArray<T> left, EquatableArray<T> right) => !left.Equals(right);
}
