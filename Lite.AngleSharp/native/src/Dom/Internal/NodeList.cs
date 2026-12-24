namespace AngleSharp.Dom
{
    using System;
    using System.Collections;
    using System.Collections.Generic;
    using System.IO;
    using System.Runtime.CompilerServices;
    using Html.Construction;

    /// <summary>
    /// Represents a list of Node instances or nodes.
    /// </summary>
    sealed class NodeList : INodeList, IConstructableNodeList
    {
        #region Fields

        internal readonly List<Node> _entries;

        /// <summary>
        /// Gets an empty node-list. Shouldn't be modified.
        /// </summary>
        internal static readonly NodeList Empty = [];

        #endregion

        #region ctor

        internal NodeList()
        {
            _entries = [];
        }

        #endregion

        #region Index

        public Node this[Int32 index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => _entries[index];
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set { _entries[index] = value; TreeVersion.Advance(); }
        }

        INode INodeList.this[Int32 index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => this[index];
        }

        #endregion

        #region Properties

        public Int32 Length
        {
            get => _entries.Count;
        }

        #endregion

        #region Internal Methods

        internal void Add(Node node)
        {
            _entries.Add(node);
            TreeVersion.Advance();
        }

        internal void AddRange(NodeList nodeList)
        {
            _entries.AddRange(nodeList._entries);
            TreeVersion.Advance();
        }

        internal void Insert(Int32 index, Node node)
        {
            _entries.Insert(index, node);
            TreeVersion.Advance();
        }

        internal void Remove(Node node)
        {
            _entries.Remove(node);
            TreeVersion.Advance();
        }

        internal void RemoveAt(Int32 index)
        {
            _entries.RemoveAt(index);
            TreeVersion.Advance();
        }

        internal Boolean Contains(Node node) => _entries.Contains(node);

        #endregion

        #region Methods

        public void ToHtml(TextWriter writer, IMarkupFormatter formatter)
        {
            for (var i = 0; i < _entries.Count; i++)
            {
                _entries[i].ToHtml(writer, formatter);
            }
        }

        #endregion

        #region IEnumerable Implementation

        public List<Node>.Enumerator GetEnumerator() => _entries.GetEnumerator();
        IEnumerator<INode> IEnumerable<INode>.GetEnumerator() => _entries.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => _entries.GetEnumerator();

        #endregion

        #region Construction

        IEnumerator<IConstructableNode> IEnumerable<IConstructableNode>.GetEnumerator() => GetEnumerator();

        void IConstructableNodeList.Clear()
        {
            _entries.Clear();
            TreeVersion.Advance();
        }

        IConstructableNode IConstructableNodeList.this[Int32 index] => _entries[index];

        #endregion
    }

    /// <summary>
    /// Lite patch 024: a counter that advances on every child-list change in any tree, so a
    /// result derived from tree structure alone can be kept until the next change. It is
    /// shared by all documents because a node list does not know its document; a change in
    /// an unrelated document only costs a recomputation.
    /// </summary>
    internal static class TreeVersion
    {
        private static Int64 _current;

        internal static Int64 Current => System.Threading.Volatile.Read(ref _current);

        internal static void Advance() => System.Threading.Interlocked.Increment(ref _current);
    }

    /// <summary>
    /// Helper interface which can remove interface dispatch overhead when used in combination with generic methods.
    /// </summary>
    internal interface INodeListAccessor
    {
        Int32 Length { get; }
        INode this[Int32 index] { get; }

        /// <summary>
        /// Gets the node at the given index if it is an element. Preferred over an
        /// "is IElement" test on the indexer, which goes through the interface cast
        /// helper on every child of every candidate.
        /// </summary>
        Boolean TryGetElement(Int32 index, out IElement element);
    }

    internal readonly struct ConcreteNodeListAccessor : INodeListAccessor
    {
        private readonly List<Node> _nodeList;

        public ConcreteNodeListAccessor(NodeList nodeList)
        {
            _nodeList = nodeList._entries;
        }

        public Int32 Length
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => _nodeList.Count;
        }

        public INode this[Int32 index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => _nodeList[index];
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Boolean TryGetElement(Int32 index, out IElement element)
        {
            var node = _nodeList[index];

            if (node.NodeType == NodeType.Element)
            {
                element = (Element)node;
                return true;
            }

            element = null!;
            return false;
        }
    }

    internal readonly struct InterfaceNodeListAccessor : INodeListAccessor
    {
        private readonly INodeList _nodeList;

        public InterfaceNodeListAccessor(INodeList nodeList)
        {
            _nodeList = nodeList;
        }

        public Int32 Length
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => _nodeList.Length;
        }

        public INode this[Int32 index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => _nodeList[index];
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Boolean TryGetElement(Int32 index, out IElement element)
        {
            if (_nodeList[index] is IElement child)
            {
                element = child;
                return true;
            }

            element = null!;
            return false;
        }
    }
}
