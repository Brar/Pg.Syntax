namespace Pg.Syntax.Syntax;

/// <summary>
/// Goes through the children of a node and of the nodes below it, without calling itself. A tree can be a million levels deep:
/// a level costs eight bytes here, because a node knows its parent.
/// </summary>
/// <remarks>It holds an array once it is below the first level, so a copy of it cannot be used beside the original.</remarks>
internal struct TreeCursor
{
    private long[]? _above;         // for each open node above this one: the slot and the child that were read last
    private int _depth;
    private Slot _children;
    private int _count;

    public TreeCursor(SyntaxNode node)
    {
        Node = node;
        SlotIndex = -1;
    }

    /// <summary>The node whose children are read.</summary>
    public SyntaxNode Node { get; private set; }

    /// <summary>The declared slot of the last child, and its place in it.</summary>
    public int SlotIndex { get; private set; }

    public int ChildIndex { get; private set; }

    /// <summary>The number of children in the current slot.</summary>
    public readonly int Count => _count;

    /// <summary>The next child of the node: a node, or null and the handle of a token.</summary>
    public bool MoveNext(out SyntaxNode? child, out int handle)
    {
        ChildIndex++;
        while (ChildIndex >= _count)
        {
            if (!MoveToNextSlot())
            {
                child = null;
                handle = TokenHandle.None;
                return false;
            }

            ChildIndex = 0;
        }

        child = _children.GetChild(ChildIndex, out handle);
        return true;
    }

    /// <summary>Goes on with the children of the child read last.</summary>
    public void Enter(SyntaxNode child)
    {
        _above ??= new long[16];
        if (_depth == _above.Length)
        {
            Array.Resize(ref _above, _depth * 2);
        }

        _above[_depth++] = ((long)SlotIndex << 32) | (uint)ChildIndex;
        Node = child;
        SlotIndex = -1;
        ChildIndex = 0;
        _count = 0;
    }

    /// <summary>Goes back to the node above. Returns whether there is one below which this began.</summary>
    public bool Leave()
    {
        if (_depth == 0)
        {
            return false;
        }

        long place = _above![--_depth];
        Node = Node.Parent!;
        SlotIndex = (int)(place >> 32);
        ChildIndex = (int)place;
        _children = Node.GetDeclaredSlot(SlotIndex);
        _count = _children.Count;
        return true;
    }

    private bool MoveToNextSlot()
    {
        if (SlotIndex + 1 >= Node.DeclaredSlotCount)
        {
            _count = 0;
            return false;
        }

        _children = Node.GetDeclaredSlot(++SlotIndex);
        _count = _children.Count;
        return true;
    }
}
