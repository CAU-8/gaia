using System;

namespace Gaia.Core;

/// <summary>
/// 키가 가장 작은 칸부터 꺼내는 힙. 키가 같으면 칸 번호가 작은 것이 먼저라 꺼내는 순서가 하나로 정해집니다.
/// 자식이 넷인 힙이고, 원소 하나를 16바이트로 묶어 칸이 많을 때 메모리를 덜 오갑니다.
/// </summary>
internal sealed class CellHeap(int capacity)
{
    internal readonly record struct Item(double Key, int Cell, int Source);

    private Item[] _items = new Item[Math.Max(capacity, 16)];

    public int Count { get; private set; }

    /// <summary>맨 위 원소. 비어 있지 않을 때만 읽습니다.</summary>
    public Item Top => _items[0];

    private static bool Less(in Item a, in Item b) => a.Key < b.Key || (a.Key == b.Key && a.Cell < b.Cell);

    public void Push(double key, int cell, int source = 0)
    {
        if (Count == _items.Length)
        {
            Array.Resize(ref _items, Count * 2);
        }
        var item = new Item(key, cell, source);
        Item[] h = _items;
        int k = Count++;
        while (k > 0)
        {
            int parent = (k - 1) >> 2;
            if (!Less(item, h[parent]))
            {
                break;
            }
            h[k] = h[parent];
            k = parent;
        }
        h[k] = item;
    }

    public Item Pop()
    {
        Item[] h = _items;
        Item top = h[0];
        int size = --Count;
        Item last = h[size];
        int k = 0;
        while (true)
        {
            int best = (4 * k) + 1;
            if (best >= size)
            {
                break;
            }
            int end = Math.Min(best + 4, size);
            for (int j = best + 1; j < end; j++)
            {
                if (Less(h[j], h[best]))
                {
                    best = j;
                }
            }
            if (!Less(h[best], last))
            {
                break;
            }
            h[k] = h[best];
            k = best;
        }
        h[k] = last;
        return top;
    }
}
