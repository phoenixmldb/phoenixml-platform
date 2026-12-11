<?xml version="1.0" encoding="UTF-8"?>
<xsl:stylesheet version="3.0"
                xmlns:xsl="http://www.w3.org/1999/XSL/Transform"
                expand-text="yes">
  <xsl:output method="html" indent="yes"/>

  <xsl:template match="/">
    <html>
      <body>
        <h1>Available books</h1>
        <xsl:apply-templates select="catalog/book[available = 'true']"/>
      </body>
    </html>
  </xsl:template>

  <xsl:template match="book">
    <article class="book">
      <h2>{title}</h2>
      <p class="author">By {author}</p>
      <p class="price">${price}</p>
    </article>
  </xsl:template>
</xsl:stylesheet>
