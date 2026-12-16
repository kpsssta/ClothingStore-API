using Microsoft.AspNetCore.Identity;
using System.Collections.Concurrent;
using System.Security.Cryptography;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();
var passwords = new PasswordHasher<string>();
var tokens = new ConcurrentDictionary<string,Session>();
var file = Environment.GetEnvironmentVariable("STORE_DB") ?? "store.db";
using (var db = new Db(file))
{
    db.Atomic(() => {
        foreach(var sql in File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"schema.sql")).Split(';'))
            if (!string.IsNullOrWhiteSpace(sql)) db.Run(sql);
        var secret = Environment.GetEnvironmentVariable("STORE_MANAGER_PASSWORD");
        if(secret?.Length >= 10)
            db.Run("INSERT OR IGNORE INTO users(login,hash,role) VALUES('manager',?,'manager')",
                passwords.HashPassword("manager",secret));
    });
}
Session? Current(HttpRequest r)
{
    var h = r.Headers.Authorization.ToString();
    if(!h.StartsWith("Bearer ") || !tokens.TryGetValue(h[7..],out var s)) return null;
    if(s.Expires > DateTime.UtcNow) return s;
    tokens.TryRemove(h[7..],out _);
    return null;
}
app.MapPost("/register", (Registration x) => {
    if(string.IsNullOrWhiteSpace(x.Login) || x.Login.Trim().Equals("manager",StringComparison.OrdinalIgnoreCase)
       || string.IsNullOrWhiteSpace(x.Phone) || string.IsNullOrWhiteSpace(x.Address)
       || string.IsNullOrEmpty(x.Password) || x.Password.Length < 8) return Results.BadRequest();
    using var db = new Db(file);
    db.Run("INSERT OR IGNORE INTO users(login,hash,phone,address,role) VALUES(?,?,?,?,'customer')",
        x.Login.Trim(),passwords.HashPassword(x.Login,x.Password),x.Phone,x.Address);
    return db.Changed == 1 ? Results.Json(new { id = db.Id },statusCode:201) : Results.Conflict();
});
app.MapPost("/login", (LoginRequest x) => {
    using var db = new Db(file);
    var u = db.Run("SELECT * FROM users WHERE login=?",x.Login?.Trim()??"").FirstOrDefault();
    if(u == null || string.IsNullOrEmpty(x.Password) ||
        passwords.VerifyHashedPassword(x.Login!, (string)u["hash"]!, x.Password)==PasswordVerificationResult.Failed)
        return Results.Unauthorized();
    var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    var session = new Session((long)u["id"]!, (string)u["role"]! == "manager",DateTime.UtcNow.AddHours(1));
    tokens[token]=session;
    return Results.Ok(new { token, session.Id, session.Manager, session.Expires });
});
app.MapGet("/products", (string? q,HttpRequest r) => {
    using var db = new Db(file);
    var products = db.Run(Current(r)?.Manager==true ? "SELECT * FROM products" : "SELECT * FROM products WHERE active=1");
    var sizes = db.Run("SELECT * FROM sizes");
    return products.Where(p => p["name"]!.ToString()!.Contains(q??"",StringComparison.OrdinalIgnoreCase))
        .Select(p=>new { product=p,sizes=sizes.Where(s=>Equals(s["product"],p["id"])) });
});
app.MapPost("/orders", (Item[] lines,HttpRequest r) => {
    var s = Current(r);
    if(s==null)return Results.Unauthorized();
    if(lines.Length is 0 or >100 || lines.Any(i=>i==null || i.Quantity is <=0 or >1000)
        || lines.Select(i=>i.SizeId).Distinct().Count()!=lines.Length) return Results.BadRequest();
    using var db = new Db(file);
    long order=0;
    try
    {
        db.Atomic(() => {
            db.Run("INSERT INTO orders(buyer) VALUES(?)",s.Id);
            order=db.Id;
            foreach(var l in lines)
            {
                db.Run("UPDATE sizes SET stock=stock-? WHERE id=? AND stock>=? AND product IN (SELECT id FROM products WHERE active=1)",l.Quantity,l.SizeId,l.Quantity);
                if(db.Changed==0) throw new StockException();
                db.Run("INSERT INTO items SELECT ?,s.id,?,p.price FROM sizes s JOIN products p ON s.product=p.id WHERE s.id=?",order,l.Quantity,l.SizeId);
                db.Run("UPDATE products SET purchases=purchases+? WHERE id=(SELECT product FROM sizes WHERE id=?)",l.Quantity,l.SizeId);
            }
        });
        return Results.Json(new { id=order },statusCode:201);
    }
    catch(StockException){return Results.Conflict("Размер недоступен или недостаточно товара");}
});
app.MapGet("/orders", (HttpRequest r, string? status,long? buyer) => {
    var s=Current(r);
    if(s==null)return Results.Unauthorized();
    if(!s.Manager && buyer!=null && buyer!=s.Id)return Results.StatusCode(403);
    using var db = new Db(file);
    var rows=db.Run("SELECT * FROM orders WHERE (?='' OR status=?) AND (?='' OR buyer=?)",
        status??"",status??"",s.Manager?buyer?.ToString()??"":s.Id.ToString(),s.Manager?buyer??0:s.Id);
    foreach(var row in rows) row["items"]=db.Run("SELECT i.*,s.letter,s.number,p.name FROM items i JOIN sizes s ON i.sizeId=s.id JOIN products p ON s.product=p.id WHERE orderId=?",row["id"]!);
    return Results.Ok(rows);
});
IResult Change(HttpRequest r,string sql,long id,object? value)
{
    var user=Current(r);
    if(user==null)return Results.Unauthorized();
    if(!user.Manager)return Results.StatusCode(403);
    if(value==null)return Results.BadRequest();
    using var db=new Db(file);
    db.Run(sql,value,id);
    return db.Changed==1?Results.NoContent():Results.NotFound();
}
app.MapPatch("/orders/{id:long}", (long id,State x,HttpRequest r)=>
    Change(r,"UPDATE orders SET status=? WHERE id=?",id,x.Status is "new" or "paid" or "sent" or "delivered"?x.Status:null));
app.MapPatch("/sizes/{id:long}", (long id,Stock x,HttpRequest r)=>
    Change(r,"UPDATE sizes SET stock=? WHERE id=?",id,x.Count>=0?x.Count:null));
app.MapPatch("/products/{id:long}", (long id,Sale x,HttpRequest r)=>
    Change(r,"UPDATE products SET active=? WHERE id=?",id,x.Active?1:0));
if(args.Contains("--selftest")) await Checks.Run(app);
else app.Run();

internal record Session(long Id,bool Manager,DateTime Expires);
internal record Registration(string Login,string Password,string Phone,string Address);
internal record LoginRequest(string Login,string Password);
internal record Item(long SizeId,int Quantity);
internal record State(string Status);
internal record Stock(int Count);
internal record Sale(bool Active);
internal class StockException : Exception { }

