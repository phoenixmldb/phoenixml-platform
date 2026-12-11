xquery version "3.1";

declare namespace catalog = "urn:phoenixml:demo";

declare function local:available-books($input) {
  for $book in $input//book
  let $price := xs:decimal($book/price)
  where $book/available = "true"
  order by $price descending
  return element row {
    attribute id { string($book/@id) },
    element title { string($book/title) },
    element price { $price }
  }
};

<results>{
  local:available-books(.)
}</results>
