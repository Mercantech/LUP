// The same ordered pairs drive the diagram, accessible result, SQL and challenge.
export function simModel(params = {}, variant = "inner") {
  const kind = ["inner","left","right","full"].includes(variant) ? variant : "inner";
  const owner = [1,2,3].includes(params.owner) ? params.owner : 0;
  const customers = [{id:1,name:"Anna"},{id:2,name:"Bo"},{id:3,name:"Clara"}];
  const orders = [1,2,1,owner || null].map((customer_id,i) => ({id:10+i,customer_id}));
  const rows = [];
  for (const c of customers) {
    const matches = orders.filter(o => o.customer_id !== null && c.id === o.customer_id);
    for (const o of matches) rows.push({customer:c.name,id:c.id,order:o.id});
    if (!matches.length && (kind === "left" || kind === "full"))
      rows.push({customer:c.name,id:c.id,order:null});
  }
  if (kind === "right" || kind === "full") {
    for (const o of orders) {
      if (!customers.some(c => c.id === o.customer_id))
        rows.push({customer:null,id:null,order:o.id});
    }
  }
  const pairs = rows.filter(r=>r.id !== null && r.order !== null).length;
  const keyword = kind.toUpperCase() + (kind === "inner" ? " JOIN" : " OUTER JOIN");
  const sql = [
    "SELECT c.name AS kunde, o.id AS ordre", "FROM customers AS c", keyword+" orders AS o",
    "  ON c.id = o.customer_id", "ORDER BY c.id NULLS LAST, o.id NULLS LAST;"
  ].join("\n");
  const runnable = [
    "WITH customers(id, name) AS (",
    "  VALUES "+customers.map(c=>"("+c.id+", '"+c.name+"')").join(", "),
    "), orders(id, customer_id) AS (",
    "  VALUES "+orders.map(o=>"("+o.id+", "+(o.customer_id ?? "NULL")+")").join(", "),
    ")", sql
  ].join("\n");
  return {kind,owner,customers,orders,rows,pairs,total:rows.length,missing:rows.length-pairs,keyword,sql,runnable};
}
