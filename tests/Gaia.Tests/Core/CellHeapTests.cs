using System;
using System.Linq;
using Gaia.Core;
using Gaia.IO;
using Xunit;

namespace Gaia.Tests.Core;

/// <summary>힙은 (키, 칸 번호) 순으로 꺼내야 합니다. 거리 전파와 웅덩이 채우기의 결과가 이 순서로 정해집니다.</summary>
public sealed class CellHeapTests
{
    [Fact]
    public void PopsByKeyThenCell()
    {
        // 키를 0~49 로 줄여 같은 키가 많이 나오게 하고, 처음 크기(16)를 넘겨 배열이 늘어나는 길도 지납니다.
        (double Key, int Cell)[] items = Enumerable.Range(0, 2000).Select(c => ((double)(c * 7919L % 50), c * 1009 % 2000)).ToArray();
        var heap = new CellHeap(0);
        foreach ((double key, int cell) in items)
        {
            heap.Push(key, cell);
        }
        (double, int)[] popped = items.Select(_ => heap.Pop()).Select(i => (i.Key, i.Cell)).ToArray();
        Assert.Equal(items.OrderBy(i => i.Key).ThenBy(i => i.Cell), popped);
        Assert.Equal(0, heap.Count);
    }

    [Fact]
    public void CrcMatchesTheStandardCheckValueAtEveryLength()
    {
        // CRC-32 의 표준 확인 값: "123456789" → 0xCBF43926.
        Assert.Equal(0xCBF43926U, Crc32.Compute("123456789"u8));
        // 8바이트씩 계산하는 길과 한 바이트씩 이어 계산하는 길이 같아야 합니다.
        byte[] data = Enumerable.Range(0, 40).Select(i => (byte)(i * 37)).ToArray();
        for (int n = 0; n <= data.Length; n++)
        {
            uint oneByOne = 0;
            for (int i = 0; i < n; i++)
            {
                oneByOne = Crc32.Update(oneByOne, data.AsSpan(i, 1));
            }
            Assert.Equal(oneByOne, Crc32.Compute(data.AsSpan(0, n)));
        }
    }
}
