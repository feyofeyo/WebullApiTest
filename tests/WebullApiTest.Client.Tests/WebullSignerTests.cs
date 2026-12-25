using WebullApiTest.Client;

namespace WebullApiTest.Client.Tests;

public class WebullSignerTests
{
    // Ejemplo publicado en https://developer.webull.com/apis/docs/authentication/signature
    private static readonly Dictionary<string, string> DocQuery = new()
    {
        ["a1"] = "webull",
        ["a2"] = "123",
        ["a3"] = "xxx",
        ["q1"] = "yyy",
    };

    private static readonly Dictionary<string, string> DocHeaders = new()
    {
        ["x-app-key"] = "776da210ab4a452795d74e726ebd74b6",
        ["x-timestamp"] = "2022-01-04T03:55:31Z",
        ["x-signature-version"] = "1.0",
        ["x-signature-algorithm"] = "HMAC-SHA256",
        ["x-signature-nonce"] = "48ef5afed43d4d91ae514aaeafbc29ba",
        ["host"] = "api.webull.com",
    };

    private const string DocBody = "{\"k1\":123,\"k2\":\"this is the api request body\",\"k3\":true,\"k4\":{\"foo\":[1,2]}}";
    private const string DocSecret = "0f50a2e853334a9aae1a783bee120c1f";

    [Fact]
    public void Sign_ejemplo_de_la_documentacion_coincide()
    {
        var signature = WebullSigner.Sign("/trade/place_order", DocQuery, DocHeaders, DocBody, DocSecret);

        Assert.Equal("WmKFpDtQMSUhCYjmgA66EX5dQo+pS4qOwu3Kl0tb6KU=", signature);
    }

    [Fact]
    public void Sign_no_depende_del_orden_de_entrada()
    {
        var reversedQuery = DocQuery.Reverse();
        var reversedHeaders = DocHeaders.Reverse();

        var signature = WebullSigner.Sign("/trade/place_order", reversedQuery, reversedHeaders, DocBody, DocSecret);

        Assert.Equal("WmKFpDtQMSUhCYjmgA66EX5dQo+pS4qOwu3Kl0tb6KU=", signature);
    }

    [Fact]
    public void Sign_sin_cuerpo_es_distinta_a_con_cuerpo()
    {
        var withBody = WebullSigner.Sign("/trade/place_order", DocQuery, DocHeaders, DocBody, DocSecret);
        var withoutBody = WebullSigner.Sign("/trade/place_order", DocQuery, DocHeaders, null, DocSecret);

        Assert.NotEqual(withBody, withoutBody);
    }
}
