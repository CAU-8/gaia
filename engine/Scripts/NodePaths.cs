using System.Collections.Concurrent;
using Godot;

namespace Gaia.Engine;

/// <summary>
/// 노드 경로를 글자마다 하나만 만들어 프로그램이 끝날 때까지 씁니다.
/// GetNode("이름") 은 부를 때마다 새 NodePath 를 만들고, 다 쓴 것은 .NET 이 다른 스레드에서 지웁니다. Godot 4.7.2 에서
/// 그 지우는 순간에 프로그램이 드물게 꺼졌습니다(약 30번에 2번, docs/pipeline.md 14장). 지울 것을 만들지 않으면 그 코드가 돌지 않습니다.
/// </summary>
public static class NodePaths
{
    private static readonly ConcurrentDictionary<string, NodePath> Cache = new();

    /// <summary>글자 경로의 NodePath. 같은 글자면 늘 같은 것을 돌려줍니다.</summary>
    public static NodePath Of(string path) => Cache.GetOrAdd(path, static p => new NodePath(p));
}
