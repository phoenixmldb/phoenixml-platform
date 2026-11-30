using System.Collections.Immutable;
using PhoenixmlDb.Core;
using PhoenixmlDb.Xdm.Nodes;
using Phoenixml.Platform.Abstractions.Documents;
using PlatformDocument = Phoenixml.Platform.Abstractions.Documents.IDocument;
using PlatformEditorCommand = Phoenixml.Platform.Abstractions.Documents.IEditorCommand;

namespace Phoenixml.Platform.Editor.Xml.Editing;

/// <summary>
/// Sets the complete text value of an element, or (internally, for Replace) the value of one
/// text node.
/// </summary>
/// <remarks>
/// <para>
/// A value edit with one text child changes that node. With several, it puts the complete value
/// in the first one that has a character other than XML whitespace (or the first one, if none
/// does) and removes the other text nodes. With none, it adds a text node after the existing
/// children. Comments and processing instructions are kept, in order.
/// </para>
/// <para>
/// A value edit rejects elements that have element children with an
/// <see cref="InvalidOperationException"/>. A text-node edit accepts them, because it changes
/// only its own node.
/// </para>
/// </remarks>
public sealed class SetTextContentCommand : PlatformEditorCommand
{
    private enum EditMode { ElementValue, TextNode }

    private enum PathTaken { None, ReplacedExistingText, CollapsedTexts, CreatedNewText }

    private readonly XmlDocument _document;
    private readonly NodeId _elementId;
    private readonly string _newText;
    private readonly EditMode _mode;
    private readonly NodeId _targetTextId; // TextNode mode only

    private PathTaken _path = PathTaken.None;
    private XdmText? _previousTextNode;   // ReplacedExistingText and CollapsedTexts
    private NodeId _textNodeId;           // id of _previousTextNode
    private XdmElement? _previousElement; // CollapsedTexts and CreatedNewText
    private NodeId _newTextId;            // allocated once; reused on redo

    // Every node that undo or redo needs and that this edit can detach. Compact keeps these ids.
    private ImmutableArray<NodeId> _referencedNodeIds = ImmutableArray<NodeId>.Empty;

    /// <summary>
    /// Initializes a new <see cref="SetTextContentCommand"/>.
    /// </summary>
    /// <param name="document">The document whose node store will be mutated.</param>
    /// <param name="elementId">The <see cref="NodeId"/> of the element to update.</param>
    /// <param name="newText">The replacement text content.</param>
    public SetTextContentCommand(XmlDocument document, NodeId elementId, string newText)
        : this(document, elementId, default, newText, EditMode.ElementValue)
    {
    }

    private SetTextContentCommand(
        XmlDocument document, NodeId elementId, NodeId targetTextId, string newText, EditMode mode)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(newText);
        _document = document;
        _elementId = elementId;
        _targetTextId = targetTextId;
        _newText = newText;
        _mode = mode;
    }

    /// <summary>
    /// Creates an edit that changes only the text node <paramref name="textId"/>, which must be
    /// a child of <paramref name="parentId"/> when the edit is applied.
    /// </summary>
    internal static SetTextContentCommand ForTextNode(
        XmlDocument document, NodeId parentId, NodeId textId, string newText) =>
        new(document, parentId, textId, newText, EditMode.TextNode);

    /// <inheritdoc/>
    public string Description => $"Set text to '{Truncate(_newText, 30)}'";

    /// <inheritdoc/>
    public IEnumerable<NodeId> ReferencedNodeIds => _referencedNodeIds;

    /// <inheritdoc/>
    public void Apply(PlatformDocument document)
    {
        // Each route makes all its checks before it changes the document.
        if (_mode == EditMode.TextNode)
        {
            var target = ResolveTargetText()
                ?? throw new InvalidOperationException(
                    $"Node {_targetTextId} is not a text child of element {_elementId}; cannot replace its text.");
            ReplaceText(target);
            return;
        }

        var element = _document.Resolve(_elementId) as XdmElement
            ?? throw new InvalidOperationException(
                $"Node {_elementId} is not an XdmElement; cannot set text content.");
        var texts = FindTextChildren(element)
            ?? throw new InvalidOperationException(
                $"Element {_elementId} has element children; SetTextContentCommand only supports elements without them.");

        switch (texts.Count)
        {
            case 0:
                CreateText(element);
                break;
            case 1:
                ReplaceText(texts[0]);
                break;
            default:
                CollapseTexts(element, texts);
                break;
        }
    }

    /// <inheritdoc/>
    public void Revert(PlatformDocument document)
    {
        switch (_path)
        {
            case PathTaken.ReplacedExistingText:
                _document.ReplaceNode(_textNodeId, _previousTextNode!);
                break;
            case PathTaken.CollapsedTexts:
                _document.ReplaceNode(_textNodeId, _previousTextNode!);
                _document.ReplaceNode(_elementId, _previousElement!);
                break;
            case PathTaken.CreatedNewText:
                // The new text node stays in the store, so redo can use the same id.
                _document.ReplaceNode(_elementId, _previousElement!);
                break;
        }
    }

    /// <inheritdoc/>
    public bool TryMergeWith(PlatformEditorCommand previous, out PlatformEditorCommand merged)
    {
        // Convention (matches UndoStack call site):
        //   this     = the already-applied command sitting on top of the stack
        //   previous = the NEW command about to be applied (confusingly named, but matches interface)
        //
        // UndoStack pushes the merged command before it applies the new one, so merge only when
        // the new command will change the same text node. Created text is not merged.
        if (previous is SetTextContentCommand next
            && next._document == _document
            && next._mode == _mode
            && next._elementId == _elementId
            && next._targetTextId == _targetTextId
            && _path is PathTaken.ReplacedExistingText or PathTaken.CollapsedTexts
            && next._path == PathTaken.None
            && NextEditChangesSameText())
        {
            // Keep the state from before the FIRST edit. Undo restores it, and redo then makes
            // the same choice of text node again, with the latest value.
            merged = new SetTextContentCommand(
                _document, _elementId, _targetTextId, next._newText, _mode)
            {
                _path = _path,
                _previousTextNode = _previousTextNode,
                _textNodeId = _textNodeId,
                _previousElement = _previousElement,
                _referencedNodeIds = _referencedNodeIds,
            };
            return true;
        }

        merged = this;
        return false;
    }

    private bool NextEditChangesSameText()
    {
        if (_mode == EditMode.TextNode)
            return ResolveTargetText() is not null;

        return _document.Resolve(_elementId) is XdmElement element
            && FindTextChildren(element) is [var text]
            && text.Id == _textNodeId;
    }

    /// <summary>Returns the target of a text-node edit, or null when its parent link is not valid.</summary>
    private XdmText? ResolveTargetText() =>
        _document.Resolve(_targetTextId) is XdmText text
        && text.Parent == _elementId
        && _document.Resolve(_elementId) is XdmElement parent
        && parent.Children.Count(id => id == _targetTextId) == 1
            ? text
            : null;

    /// <summary>Returns the text children in order, or null when there is an element child.</summary>
    private List<XdmText>? FindTextChildren(XdmElement element)
    {
        var texts = new List<XdmText>();
        foreach (var childId in element.Children)
        {
            switch (_document.Resolve(childId))
            {
                case XdmElement:
                    return null;
                case XdmText text:
                    texts.Add(text);
                    break;
            }
        }
        return texts;
    }

    private void ReplaceText(XdmText text)
    {
        _previousTextNode = text;
        _textNodeId = text.Id;
        _previousElement = null;
        _referencedNodeIds = ImmutableArray.Create(text.Id);
        _document.ReplaceNode(text.Id, WithValue(text, _newText));
        _path = PathTaken.ReplacedExistingText;
    }

    private void CollapseTexts(XdmElement element, List<XdmText> texts)
    {
        var target = texts.Find(text => HasNonXmlWhitespace(text.Value)) ?? texts[0];
        var removedIds = texts.Select(text => text.Id).Where(id => id != target.Id).ToHashSet();
        var children = element.Children.Where(id => !removedIds.Contains(id)).ToImmutableArray();

        _previousTextNode = target;
        _textNodeId = target.Id;
        _previousElement = element;
        _referencedNodeIds = element.Children.ToImmutableArray();
        _document.ReplaceNode(target.Id, WithValue(target, _newText));
        _document.ReplaceNode(_elementId, WithChildren(element, children));
        _path = PathTaken.CollapsedTexts;
    }

    private void CreateText(XdmElement element)
    {
        if (_newTextId == default)
        {
            _newTextId = _document.AllocateNodeId();
            _document.AddNode(new XdmText
            {
                Id = _newTextId,
                TreeOrdinal = element.TreeOrdinal,
                Document = element.Document,
                Parent = _elementId,
                Value = _newText,
            });
        }
        else if (_document.Resolve(_newTextId) is not XdmText)
        {
            throw new InvalidOperationException(
                $"Text node {_newTextId} is missing; cannot add it to element {_elementId} again.");
        }

        var children = element.Children.Append(_newTextId).ToImmutableArray();
        _previousTextNode = null;
        _previousElement = element;
        _referencedNodeIds = children;
        _document.ReplaceNode(_elementId, WithChildren(element, children));
        _path = PathTaken.CreatedNewText;
    }

    // XML whitespace only. string.IsNullOrWhiteSpace also accepts characters such as U+00A0.
    private static bool HasNonXmlWhitespace(string value)
    {
        foreach (var c in value)
        {
            if (c is not (' ' or '\t' or '\r' or '\n'))
                return true;
        }
        return false;
    }

    private static XdmText WithValue(XdmText source, string newValue) =>
        new()
        {
            Id = source.Id,
            TreeOrdinal = source.TreeOrdinal,
            Document = source.Document,
            SourceLine = source.SourceLine,
            SourceColumn = source.SourceColumn,
            Parent = source.Parent,
            BaseUri = source.BaseUri,
            CopySourceBaseUri = source.CopySourceBaseUri,
            Value = newValue,
        };

    private static XdmElement WithChildren(XdmElement source, IReadOnlyList<NodeId> newChildren) =>
        new()
        {
            Id = source.Id,
            TreeOrdinal = source.TreeOrdinal,
            Document = source.Document,
            SourceLine = source.SourceLine,
            SourceColumn = source.SourceColumn,
            Parent = source.Parent,
            BaseUri = source.BaseUri,
            CopySourceBaseUri = source.CopySourceBaseUri,
            Namespace = source.Namespace,
            LocalName = source.LocalName,
            Prefix = source.Prefix,
            Attributes = source.Attributes,
            Children = newChildren,
            NamespaceDeclarations = source.NamespaceDeclarations,
            TypeAnnotation = source.TypeAnnotation,
            IsIdContent = source.IsIdContent,
        };

    private static string Truncate(string s, int max) =>
        s.Length <= max ? s : s[..(max - 1)] + "…";
}
