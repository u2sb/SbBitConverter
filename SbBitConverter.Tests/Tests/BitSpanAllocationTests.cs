using System.Runtime.CompilerServices;
using Sb.Extensions.System;
using Xunit;

namespace SbBitConverter.Tests.Tests;

/// <summary>验证位视图热路径的零分配契约：构造、Slice、Get、Set、CopyBits、WriteBits、GetUInt16。</summary>
/// <remarks><see cref="GC.GetAllocatedBytesForCurrentThread" /> 只统计当前线程，故测试保持同步，并在 JIT 预热后以 10^5 次循环检查分配增量为 0。</remarks>
public class BitSpanAllocationTests
{
  private const int HotIterations = 100_000;
  private const int WarmupIterations = 1_000;

  [Fact]
  public void BitSpanHotPath_ZeroAllocations()
  {
    var buffer = new byte[64];      // 512 位
    var destination = new byte[64]; // CopyBits 目标（512 位 ≥ 200）
    var source = new byte[64];

    for (var i = 0; i < WarmupIterations; i++)
    {
      _ = SpanHotPath(buffer, destination, source, i);
    }

    _ = GC.GetAllocatedBytesForCurrentThread();
    var before = GC.GetAllocatedBytesForCurrentThread();
    for (var i = 0; i < HotIterations; i++)
    {
      _ = SpanHotPath(buffer, destination, source, i);
    }

    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0, allocated);
  }

  [Fact]
  public void BitMemoryHotPath_ZeroAllocations()
  {
    var buffer = new byte[64];
    var destination = new byte[64];
    var source = new byte[64];

    for (var i = 0; i < WarmupIterations; i++)
    {
      _ = MemoryHotPath(buffer, destination, source, i);
    }

    _ = GC.GetAllocatedBytesForCurrentThread();
    var before = GC.GetAllocatedBytesForCurrentThread();
    for (var i = 0; i < HotIterations; i++)
    {
      _ = MemoryHotPath(buffer, destination, source, i);
    }

    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert.Equal(0, allocated);
  }

  [Fact]
  public async Task BitMemory_AcrossAwait_RemainsReadableAndWritable()
  {
    var buffer = new byte[] { 0xCD, 0x01 };
    var holder = new BitMemoryHolder { View = new BitMemory(buffer.AsMemory()) };

    await Task.Yield();

    Assert.True(holder.View.Get(0));
    Assert.True(holder.View.Get(8));

    holder.View.Set(1, true); // 0xCD 的 bit1 由 0 置 1，结果为 0xCF。
    await Task.Delay(1);

    Assert.Equal(0xCF, buffer[0]);
    Assert.True(holder.View.Get(1));
    Assert.False(holder.View.Get(4));

    // 0xCF 的 6 位已置位，加上 bit8 共 7 位为 true。
    Assert.Equal(7, holder.View.ToBoolArray().Count(static value => value));

    // 跨线程写入后（同一 Memory 视图）仍可读。
    await Task.Run(() => buffer[1] = 0x03);
    Assert.True(holder.View.Get(8));
    Assert.True(holder.View.Get(9));

    var slice = holder.View.Slice(8, 8);
    Assert.True(slice.Get(0));
    Assert.True(slice.Get(1));
    Assert.False(slice.Get(2));
  }

  /// <summary>可写位视图热路径：构造 / Slice / Get / Set / CopyBits / WriteBits / GetUInt16/32 / GetByte。</summary>
  [MethodImpl(MethodImplOptions.NoInlining)]
  private static long SpanHotPath(byte[] buffer, byte[] destination, byte[] source, int iteration)
  {
    var view = new BitSpan(buffer, bitCount: 480, startBitOffset: iteration & 7); // 61 字节需求 ≤ 64
    var slice = view.Slice(7, 128);

    var flag = slice.Get(iteration & 63);
    slice.Set(5, flag);
    view.Set(iteration & 479, !flag);

    view.CopyBits(destination, bitOffset: 2, bitCount: 200);
    view.WriteBits(source, bitOffset: 4, bitCount: 100);

    var uint16 = view.GetUInt16(offset: 9, length: 16);
    var uint32 = view.GetUInt32(offset: 0, length: 32);
    var byteValue = view.GetByte(offset: 33, length: 8);

    return uint16 + uint32 + byteValue + (flag ? 1 : 0);
  }

  /// <summary><see cref="BitMemory" /> 热路径：构造 / Slice / Get / Set / CopyBits / WriteBits / GetUInt16。</summary>
  [MethodImpl(MethodImplOptions.NoInlining)]
  private static long MemoryHotPath(byte[] buffer, byte[] destination, byte[] source, int iteration)
  {
    var view = new BitMemory(buffer.AsMemory(), bitCount: 480, startBitOffset: iteration & 7);
    var slice = view.Slice(7, 128);

    var flag = slice.Get(iteration & 63);
    slice.Set(5, flag);
    view.Set(iteration & 479, !flag);

    view.CopyBits(destination, bitOffset: 2, bitCount: 200);
    view.WriteBits(source, bitOffset: 4, bitCount: 100);

    var uint16 = view.GetUInt16(offset: 9, length: 16);

    return uint16 + (flag ? 1 : 0);
  }

  /// <summary>跨 <c>await</c> 保存 <see cref="BitMemory" /> 的容器（字段持有普通 struct，非 ref struct）。</summary>
  private sealed class BitMemoryHolder
  {
    public BitMemory View { get; set; }
  }
}
