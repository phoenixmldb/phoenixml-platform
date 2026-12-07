using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Schema;
using PhoenixmlDb.Core;
using PhoenixmlDb.Xdm.Nodes;
using Phoenixml.Platform.Editor.Xml.Validation;
using Xunit;
using PlatformDocumentId = Phoenixml.Platform.Abstractions.Documents.DocumentId;

namespace Phoenixml.Platform.Editor.Xml.Tests.Validation;

public class SchemaCompletionServiceTests
{
    private const string Xsd = """
        <?xml version="1.0"?>
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema">
          <xs:element name="shop">
            <xs:complexType>
              <xs:sequence>
                <xs:element name="item" maxOccurs="unbounded">
                  <xs:complexType>
                    <xs:sequence>
                      <xs:element name="size">
                        <xs:simpleType>
                          <xs:restriction base="xs:string">
                            <xs:enumeration value="small"/>
                            <xs:enumeration value="large"/>
                          </xs:restriction>
                        </xs:simpleType>
                      </xs:element>
                      <xs:element name="price" type="xs:decimal"/>
                    </xs:sequence>
                    <xs:attribute name="id" type="xs:string"/>
                    <xs:attribute name="stock" type="xs:boolean"/>
                    <xs:attribute name="kind">
                      <xs:simpleType>
                        <xs:restriction base="xs:string">
                          <xs:enumeration value="new"/>
                          <xs:enumeration value="used"/>
                        </xs:restriction>
                      </xs:simpleType>
                    </xs:attribute>
                  </xs:complexType>
                </xs:element>
              </xs:sequence>
            </xs:complexType>
          </xs:element>
        </xs:schema>
        """;

    private static XmlSchemaSet Schemas()
    {
        var set = new XmlSchemaSet();
        using var reader = XmlReader.Create(new StringReader(Xsd));
        set.Add(targetNamespace: null, reader);
        set.Compile();
        return set;
    }

    private static XmlDocument Doc()
    {
        var (result, ns) = XmlDocument.ParseXml(
            "<shop><item id=\"a\" stock=\"true\" kind=\"new\"><size>small</size><price>1</price></item></shop>");
        return new XmlDocument(PlatformDocumentId.New(), source: null, "t.xml", result, ns);
    }

    private static XdmElement Find(XmlDocument doc, string name)
    {
        var stack = new System.Collections.Generic.Stack<NodeId>(doc.Root.Children);
        while (stack.Count > 0)
        {
            if (doc.Resolve(stack.Pop()) is not XdmElement el) continue;
            if (el.LocalName == name) return el;
            foreach (var c in el.Children) stack.Push(c);
        }

        throw new InvalidOperationException(name);
    }

    private static XdmAttribute Attr(XmlDocument doc, XdmElement owner, string name) =>
        owner.Attributes.Select(id => (XdmAttribute)doc.Resolve(id)!).Single(a => a.LocalName == name);

    [Fact]
    public void ElementNamesAreTheParentsDeclaredChildren()
    {
        var doc = Doc();
        var names = SchemaCompletionService.NameCandidates(doc, Find(doc, "size").Id, Schemas());

        Assert.Equal(["size", "price"], names);
    }

    [Fact]
    public void AttributeNamesExcludeAttributesAlreadyPresent()
    {
        var doc = Doc();
        var item = Find(doc, "item");

        var names = SchemaCompletionService.NameCandidates(doc, Attr(doc, item, "id").Id, Schemas());

        Assert.Empty(names);
    }

    [Fact]
    public void ValuesOfAnEnumeratedAttributeAreItsMembers()
    {
        var doc = Doc();
        var values = SchemaCompletionService.ValueCandidates(doc, Attr(doc, Find(doc, "item"), "kind").Id, Schemas());

        Assert.Equal(["new", "used"], values);
    }

    [Fact]
    public void ValuesOfABooleanAttributeAreTrueAndFalse()
    {
        var doc = Doc();
        var values = SchemaCompletionService.ValueCandidates(doc, Attr(doc, Find(doc, "item"), "stock").Id, Schemas());

        Assert.Equal(["true", "false"], values);
    }

    [Fact]
    public void ValuesOfAnEnumeratedElementAreItsMembers()
    {
        var doc = Doc();

        Assert.Equal(["small", "large"], SchemaCompletionService.ValueCandidates(doc, Find(doc, "size").Id, Schemas()));
        Assert.Empty(SchemaCompletionService.ValueCandidates(doc, Find(doc, "price").Id, Schemas()));
    }
}
