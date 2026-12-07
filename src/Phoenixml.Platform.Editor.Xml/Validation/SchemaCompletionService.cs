using System.Xml.Schema;
using PhoenixmlDb.Core;
using PhoenixmlDb.Xdm.Nodes;

namespace Phoenixml.Platform.Editor.Xml.Validation;

/// <summary>
/// Schema-derived suggestions for the tree view's inline editors: what a node can be renamed to,
/// and which values an attribute or text-only element accepts.
/// </summary>
public static class SchemaCompletionService
{
    private static readonly IReadOnlyList<string> Empty = [];

    /// <summary>
    /// Names the node could take: for an element, the declared child elements of its parent;
    /// for an attribute, the declared attributes of its element that are not already present.
    /// </summary>
    /// <param name="doc">The document containing the node.</param>
    /// <param name="nodeId">The element or attribute being renamed.</param>
    /// <param name="schemas">The bound schema set.</param>
    public static IReadOnlyList<string> NameCandidates(XmlDocument doc, NodeId nodeId, XmlSchemaSet schemas)
    {
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(schemas);

        var node = doc.Resolve(nodeId);
        var parentId = node switch
        {
            XdmElement el => el.Parent,
            XdmAttribute attr => attr.Parent,
            _ => null,
        };
        if (parentId is not NodeId pid) return Empty;

        var options = SchemaInsertOptionsService.Resolve(doc, pid, schemas);
        return node is XdmElement ? options.ChildElementNames : options.AttributeNames;
    }

    /// <summary>
    /// Values the node accepts according to its simple type: enumeration members, or
    /// <c>true</c>/<c>false</c> for booleans. Empty when the type does not constrain the value.
    /// </summary>
    /// <param name="doc">The document containing the node.</param>
    /// <param name="nodeId">The attribute or text-only element being edited.</param>
    /// <param name="schemas">The bound schema set.</param>
    public static IReadOnlyList<string> ValueCandidates(XmlDocument doc, NodeId nodeId, XmlSchemaSet schemas)
    {
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(schemas);

        switch (doc.Resolve(nodeId))
        {
            case XdmElement el:
                return SchemaElementResolver.Resolve(doc, el.Id, schemas) is { } decl
                    ? ValuesOf(decl.ElementSchemaType)
                    : Empty;

            case XdmAttribute attr when attr.Parent is NodeId ownerId:
                if (SchemaElementResolver.Resolve(doc, ownerId, schemas) is not { } owner
                    || owner.ElementSchemaType is not XmlSchemaComplexType complex)
                    return Empty;
                foreach (XmlSchemaAttribute use in complex.AttributeUses.Values)
                {
                    if (string.Equals(use.QualifiedName.Name, attr.LocalName, StringComparison.Ordinal))
                        return ValuesOf(use.AttributeSchemaType);
                }

                return Empty;

            default:
                return Empty;
        }
    }

    private static List<string> ValuesOf(XmlSchemaType? type)
    {
        var values = new List<string>();
        for (var t = type; t is not null && values.Count == 0; t = t.BaseXmlSchemaType)
        {
            if (t is XmlSchemaSimpleType { Content: XmlSchemaSimpleTypeRestriction restriction })
            {
                foreach (var facet in restriction.Facets)
                {
                    if (facet is XmlSchemaEnumerationFacet e && e.Value is not null)
                        values.Add(e.Value);
                }
            }

            if (t.TypeCode == System.Xml.Schema.XmlTypeCode.Boolean && values.Count == 0)
                return ["true", "false"];
        }

        return values;
    }
}
