using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Http.Features;
using System.Text.Json;

internal class Checks : IHttpRequestBodyDetectionFeature
{
    public bool CanHaveBody => true;
    public static async Task Run(WebApplication app)
    {
        var endpoints=((IEndpointRouteBuilder)app).DataSources.SelectMany(s=>s.Endpoints).OfType<RouteEndpoint>().ToList();
        string token="";
        async Task<string> Call(string method,string path,int expected,object? body=null)
        {
            var ctx=new DefaultHttpContext { RequestServices=app.Services };
            var route=path.Split('?')[0];
            var pattern=System.Text.RegularExpressions.Regex.Replace(route,"/[0-9]+$","/{id:long}");
            var ep=endpoints.Single(e=>e.RoutePattern.RawText==pattern && e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains(method));
            ctx.Request.Method=method;
            ctx.Request.Path=route;
            if(path.Contains('?'))ctx.Request.QueryString=new QueryString("?"+path.Split('?')[1]);
            if(route!=pattern)ctx.Request.RouteValues["id"]=route.Split('/').Last();
            if(token!="")ctx.Request.Headers.Authorization="Bearer "+token;
            if(body!=null)
            {
                ctx.Features.Set<IHttpRequestBodyDetectionFeature>(new Checks());
                ctx.Request.ContentType="application/json";
                ctx.Request.Body=new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(body));
                ctx.Request.ContentLength=ctx.Request.Body.Length;
            }
            using var output=new MemoryStream();
            ctx.Response.Body=output;
            await ep.RequestDelegate!(ctx);
            Console.WriteLine($"{method} {path}  {ctx.Response.StatusCode}");
            if(ctx.Response.StatusCode!=expected)throw new Exception("Ожидался HTTP "+expected);
            return System.Text.Encoding.UTF8.GetString(output.ToArray());
        }
        var user=new {login="client",password="Example123",phone="0000000000",address="Учебный адрес"};
        await Call("GET","/products",200);
        await Call("GET","/products?q=лето",200);
        await Call("GET","/orders",401);
        await Call("POST","/register",201,user);
        await Call("POST","/register",409,user);
        token=JsonDocument.Parse(await Call("POST","/login",200,user)).RootElement.GetProperty("token").GetString()!;
        await Call("POST","/orders",409,new[]{new{sizeId=1,quantity=1},new{sizeId=2,quantity=999}});
        if(!((await Call("GET","/products",200)).Contains("\"stock\":12")))throw new Exception("Откат");
        await Call("POST","/orders",201,new[]{new{sizeId=1,quantity=2}});
        await Call("GET","/orders?status=new",200);
        await Call("GET","/orders?buyer=1",403);
        await Call("PATCH","/sizes/1",403,new{count=1});
        token=JsonDocument.Parse(await Call("POST","/login",200,new{login="manager",password=Environment.GetEnvironmentVariable("STORE_MANAGER_PASSWORD")})).RootElement.GetProperty("token").GetString()!;
        await Call("GET","/orders?buyer=2",200);
        await Call("PATCH","/orders/1",204,new{status="paid"});
        await Call("PATCH","/sizes/1",204,new{count=15});
        await Call("PATCH","/products/1",204,new{active=false});
        await Call("PATCH","/products/1",204,new{active=true});
    }
}
