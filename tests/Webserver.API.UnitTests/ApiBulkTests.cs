// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using NUnit.Framework;
using RichardSzalay.MockHttp;
using Siemens.Simatic.S7.Webserver.API.Enums;
using Siemens.Simatic.S7.Webserver.API.Exceptions;
using Siemens.Simatic.S7.Webserver.API.Models;
using Siemens.Simatic.S7.Webserver.API.Models.Requests;
using Siemens.Simatic.S7.Webserver.API.Services.PlcProgram;
using Siemens.Simatic.S7.Webserver.API.Services.RequestHandling;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Webserver.API.UnitTests
{
    class ApiBulkTests : Base
    {
        [Test]
        public void ApiBulk_RequestsSameId_ThrowsArgumentException()
        {
            var mockHttp = new MockHttpMessageHandler();
            // Setup a respond for the user api (including a wildcard in the URL)
            mockHttp.When(HttpMethod.Post, $"https://{Ip}/api/jsonrpc")
                .Respond("application/json", ResponseStrings.ApiBrowseResponse); // Respond with JSON
            // Inject the handler or client into your application code
            var client = new HttpClient(mockHttp);
            client.BaseAddress = new Uri($"https://{Ip}");
            TestHandler = new ApiHttpClientRequestHandler(client, ApiRequestFactory, ApiResponseChecker, ApiRequestSplitter);

            var requests = new List<ApiRequest>();
            for (int i = 0; i < 100; i++)
            {
                requests.Add(new ApiRequest("", "2.0", i.ToString()));
            }
            requests.Add(new ApiRequest("Api.Ping", "2.0", "10"));
            Assert.ThrowsAsync<ArgumentException>(async () => await TestHandler.ApiBulkAsync(requests));
        }

        [Test]
        public async Task ApiBulk_Send100RequestsWithUniqueIds_Returns100SucessfulResponses()
        {
            var mockHttp = new MockHttpMessageHandler();
            // Setup a respond for the user api (including a wildcard in the URL)
            mockHttp.When(HttpMethod.Post, $"https://{Ip}/api/jsonrpc")
                .Respond("application/json", ResponseStrings.ApiBulkManyResponses); // Respond with JSON
            // Inject the handler or client into your application code
            var client = new HttpClient(mockHttp);
            client.BaseAddress = new Uri($"https://{Ip}");
            TestHandler = new ApiHttpClientRequestHandler(client, ApiRequestFactory, ApiResponseChecker, ApiRequestSplitter);
            var requests = new List<ApiRequest>();
            for (int i = 0; i < 100; i++)
            {
                requests.Add(new ApiRequest("Api.Ping", "2.0", i.ToString()));
            }
            var response = await TestHandler.ApiBulkAsync(requests);
            Assert.That(response.SuccessfulResponses.Count(), Is.EqualTo(100));
        }

        [Test]
        public void ApiBulk_RequestBiggerThanMaxReqSize_Throws()
        {
            var mockHttp = new MockHttpMessageHandler();
            // Setup a respond for the user api (including a wildcard in the URL)
            mockHttp.When(HttpMethod.Post, $"https://{Ip}/api/jsonrpc")
                .Respond("application/json", ResponseStrings.ApiBulkManyResponses); // Respond with JSON -> 100 requests
            // Inject the handler or client into your application code
            var client = new HttpClient(mockHttp);
            client.BaseAddress = new Uri($"https://{Ip}");
            TestHandler = new ApiHttpClientRequestHandler(client, ApiRequestFactory, ApiResponseChecker, ApiRequestSplitter);
            var requests = new List<IApiRequest>();

            var sampleReq = new ApiRequest("Api.Ping100SizeUsingCharsEx", "2.0", ReqIdGenerator.Generate());

            if (sampleReq.Params != null)
            {
                sampleReq.Params = sampleReq.Params
                    .Where(el => el.Value != null)
                    .ToDictionary(x => x.Key, x => x.Value);
            }
            string serialized = JsonConvert.SerializeObject(sampleReq, new JsonSerializerSettings()
            { NullValueHandling = NullValueHandling.Ignore, ContractResolver = new CamelCasePropertyNamesContractResolver() });
            byte[] byteArr = Encoding.UTF8.GetBytes(serialized);
            // size should be ~100
            var sizeofArr = byteArr.Length;
            Assert.That(sizeofArr, Is.GreaterThan(90).And.LessThan(110));
            TestHandler.MaxRequestSize = 5; // -> 20 chunks
            requests.Add(sampleReq);
            requests = ApiRequestFactory.GetApiBulkRequestWithUniqueIds(requests).ToList();
            Assert.ThrowsAsync<ApiRequestBiggerThanMaxMessageSizeException>(async () =>
            {
                await TestHandler.ApiBulkAsync(requests);
            });
        }

        [Test]
        public void ApiBulk_SecondAndTherebyLastRequestBiggerThanMaxReqSize_Throws()
        {
            var mockHttp = new MockHttpMessageHandler();
            // Setup a respond for the user api (including a wildcard in the URL)
            mockHttp.When(HttpMethod.Post, $"https://{Ip}/api/jsonrpc")
                .Respond("application/json", ResponseStrings.ApiBulkManyResponses); // Respond with JSON -> 100 requests
            // Inject the handler or client into your application code
            var client = new HttpClient(mockHttp);
            client.BaseAddress = new Uri($"https://{Ip}");
            TestHandler = new ApiHttpClientRequestHandler(client, ApiRequestFactory, ApiResponseChecker, ApiRequestSplitter);
            var requests = new List<IApiRequest>();

            var sampleReqLittleBytes = new ApiRequest("Api.Ping", "2.0", ReqIdGenerator.Generate());
            if (sampleReqLittleBytes.Params != null)
            {
                sampleReqLittleBytes.Params = sampleReqLittleBytes.Params
                    .Where(el => el.Value != null)
                    .ToDictionary(x => x.Key, x => x.Value);
            }
            string sampleReqLittleBytesSerialized = JsonConvert.SerializeObject(sampleReqLittleBytes, new JsonSerializerSettings()
            { NullValueHandling = NullValueHandling.Ignore, ContractResolver = new CamelCasePropertyNamesContractResolver() });
            byte[] byteArrLittleBytes = Encoding.UTF8.GetBytes(sampleReqLittleBytesSerialized);

            var sampleReq = new ApiRequest("Api.Ping100SizeUsingCharsEx", "2.0", ReqIdGenerator.Generate());
            if (sampleReq.Params != null)
            {
                sampleReq.Params = sampleReq.Params
                    .Where(el => el.Value != null)
                    .ToDictionary(x => x.Key, x => x.Value);
            }
            string serialized = JsonConvert.SerializeObject(sampleReq, new JsonSerializerSettings()
            { NullValueHandling = NullValueHandling.Ignore, ContractResolver = new CamelCasePropertyNamesContractResolver() });
            byte[] byteArr = Encoding.UTF8.GetBytes(serialized);

            TestHandler.MaxRequestSize = byteArrLittleBytes.Length + 5;
            Assert.That(byteArr.Length, Is.GreaterThan(TestHandler.MaxRequestSize));
            requests.Add(sampleReqLittleBytes);
            requests.Add(sampleReq);
            requests = ApiRequestFactory.GetApiBulkRequestWithUniqueIds(requests).ToList();
            var exc = Assert.ThrowsAsync<ApiRequestBiggerThanMaxMessageSizeException>(async () =>
            {
                await TestHandler.ApiBulkAsync(requests);
            });
            Assert.That(exc.Message, Contains.Substring("exceeds MaxRequestSize"));
        }

        [Test]
        public void ApiBulk_SecondRequestBiggerThanMaxReqSize_ThirdValid_Throws()
        {
            var mockHttp = new MockHttpMessageHandler();
            // Setup a respond for the user api (including a wildcard in the URL)
            mockHttp.When(HttpMethod.Post, $"https://{Ip}/api/jsonrpc")
                .Respond("application/json", ResponseStrings.ApiBulkManyResponses); // Respond with JSON -> 100 requests
            // Inject the handler or client into your application code
            var client = new HttpClient(mockHttp);
            client.BaseAddress = new Uri($"https://{Ip}");
            TestHandler = new ApiHttpClientRequestHandler(client, ApiRequestFactory, ApiResponseChecker, ApiRequestSplitter);
            var requests = new List<IApiRequest>();

            var sampleReqLittleBytes = new ApiRequest("Api.Ping", "2.0", ReqIdGenerator.Generate());
            if (sampleReqLittleBytes.Params != null)
            {
                sampleReqLittleBytes.Params = sampleReqLittleBytes.Params
                    .Where(el => el.Value != null)
                    .ToDictionary(x => x.Key, x => x.Value);
            }
            string sampleReqLittleBytesSerialized = JsonConvert.SerializeObject(sampleReqLittleBytes, new JsonSerializerSettings()
            { NullValueHandling = NullValueHandling.Ignore, ContractResolver = new CamelCasePropertyNamesContractResolver() });
            byte[] byteArrLittleBytes = Encoding.UTF8.GetBytes(sampleReqLittleBytesSerialized);

            var sampleReq = new ApiRequest("Api.Ping100SizeUsingCharsEx", "2.0", ReqIdGenerator.Generate());
            if (sampleReq.Params != null)
            {
                sampleReq.Params = sampleReq.Params
                    .Where(el => el.Value != null)
                    .ToDictionary(x => x.Key, x => x.Value);
            }
            string serialized = JsonConvert.SerializeObject(sampleReq, new JsonSerializerSettings()
            { NullValueHandling = NullValueHandling.Ignore, ContractResolver = new CamelCasePropertyNamesContractResolver() });
            byte[] byteArr = Encoding.UTF8.GetBytes(serialized);

            TestHandler.MaxRequestSize = byteArrLittleBytes.Length + 5;
            Assert.That(byteArr.Length, Is.GreaterThan(TestHandler.MaxRequestSize));
            requests.Add(sampleReqLittleBytes);
            requests.Add(sampleReq);
            var sampleReqLittleBytes2 = new ApiRequest("Api.Ping", "2.0", ReqIdGenerator.Generate());
            requests.Add(sampleReqLittleBytes2);
            requests = ApiRequestFactory.GetApiBulkRequestWithUniqueIds(requests).ToList();
            var exc = Assert.ThrowsAsync<ApiRequestBiggerThanMaxMessageSizeException>(async () =>
            {
                await TestHandler.ApiBulkAsync(requests);
            });
            Assert.That(exc.Message, Contains.Substring("exceeds MaxRequestSize"));
        }

        [Test]
        public async Task ApiBulk_BiggerThanMaxRequestSize_Chunked()
        {
            var mockHttp = new MockHttpMessageHandler();
            // Setup a respond for the user api (including a wildcard in the URL)
            mockHttp.When(HttpMethod.Post, $"https://{Ip}/api/jsonrpc")
                .Respond("application/json", ResponseStrings.ApiBulkManyResponses); // Respond with JSON -> 100 requests
            // Inject the handler or client into your application code
            var client = new HttpClient(mockHttp);
            client.BaseAddress = new Uri($"https://{Ip}");
            TestHandler = new ApiHttpClientRequestHandler(client, ApiRequestFactory, ApiResponseChecker, ApiRequestSplitter);
            var requests = new List<IApiRequest>();

            var sampleReq = new ApiRequest("Api.Ping100SizeUsingCharsEx", "2.0", ReqIdGenerator.Generate());

            if (sampleReq.Params != null)
            {
                sampleReq.Params = sampleReq.Params
                    .Where(el => el.Value != null)
                    .ToDictionary(x => x.Key, x => x.Value);
            }
            string serialized = JsonConvert.SerializeObject(sampleReq, new JsonSerializerSettings()
            { NullValueHandling = NullValueHandling.Ignore, ContractResolver = new CamelCasePropertyNamesContractResolver() });
            byte[] byteArr = Encoding.UTF8.GetBytes(serialized);
            // size should be ~100
            var sizeofArr = byteArr.Length;
            Assert.That(sizeofArr, Is.GreaterThan(90).And.LessThan(110));
            TestHandler.MaxRequestSize = 150; // -> 1 request per chunk chunk
            requests.Add(sampleReq);
            requests.Add(new ApiRequest("Api.Ping100SizeUsingCharsEx", "2.0", ReqIdGenerator.Generate()));
            requests.Add(new ApiRequest("Api.Ping100SizeUsingCharsEx", "2.0", ReqIdGenerator.Generate()));
            requests.Add(new ApiRequest("Api.Ping100SizeUsingCharsEx", "2.0", ReqIdGenerator.Generate()));
            requests.Add(new ApiRequest("Api.Ping100SizeUsingCharsEx", "2.0", ReqIdGenerator.Generate()));
            var response = await TestHandler.ApiBulkAsync(requests);
            Assert.That(response.SuccessfulResponses.Count(), Is.EqualTo(5 * 100)); // 5 requests, the answer (105) has 100 success
        }

        [Test]
        public async Task ApiBulk_BiggerThanMaxRequestSize_ChunkedWithMultipleWithinChunk()
        {
            var mockHttp = new MockHttpMessageHandler();
            // Setup a respond for the user api (including a wildcard in the URL)
            mockHttp.When(HttpMethod.Post, $"https://{Ip}/api/jsonrpc")
                .Respond("application/json", ResponseStrings.ApiBulkManyResponses); // Respond with JSON -> 100 requests
            // Inject the handler or client into your application code
            var client = new HttpClient(mockHttp);
            client.BaseAddress = new Uri($"https://{Ip}");
            TestHandler = new ApiHttpClientRequestHandler(client, ApiRequestFactory, ApiResponseChecker, ApiRequestSplitter);
            var requests = new List<IApiRequest>();

            var sampleReq = new ApiRequest("Api.Ping100SizeUsingCharsEx", "2.0", ReqIdGenerator.Generate());

            if (sampleReq.Params != null)
            {
                sampleReq.Params = sampleReq.Params
                    .Where(el => el.Value != null)
                    .ToDictionary(x => x.Key, x => x.Value);
            }
            string serialized = JsonConvert.SerializeObject(sampleReq, new JsonSerializerSettings()
            { NullValueHandling = NullValueHandling.Ignore, ContractResolver = new CamelCasePropertyNamesContractResolver() });
            byte[] byteArr = Encoding.UTF8.GetBytes(serialized);
            // size should be ~100
            var sizeofArr = byteArr.Length;
            Assert.That(sizeofArr, Is.GreaterThan(90).And.LessThan(110));
            TestHandler.MaxRequestSize = 350; // -> 3 request per chunk chunk
            requests.Add(sampleReq);
            requests.Add(new ApiRequest("Api.Ping100SizeUsingCharsEx", "2.0", ReqIdGenerator.Generate()));
            requests.Add(new ApiRequest("Api.Ping100SizeUsingCharsEx", "2.0", ReqIdGenerator.Generate()));
            requests.Add(new ApiRequest("Api.Ping100SizeUsingCharsEx", "2.0", ReqIdGenerator.Generate()));
            requests.Add(new ApiRequest("Api.Ping100SizeUsingCharsEx", "2.0", ReqIdGenerator.Generate()));
            var response = await TestHandler.ApiBulkAsync(requests);
            Assert.That(response.SuccessfulResponses.Count(), Is.EqualTo(2 * 100)); // 5 requests, the answer (105) has 100 success
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public async Task PlcProgramBulkRead_ThreeVariables_ReturnsOneResponsePerVariable(bool useData, bool synchronous)
        {
            var mockHttp = new MockHttpMessageHandler();
            string requestBody = null;
            mockHttp.When(HttpMethod.Post, $"https://{Ip}/api/jsonrpc")
                .Respond(request =>
                {
                    requestBody = request.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    var responses = new JArray();
                    foreach (var apiRequest in JArray.Parse(requestBody))
                    {
                        responses.Add(new JObject
                        {
                            ["jsonrpc"] = "2.0",
                            ["id"] = apiRequest["id"],
                            ["result"] = true
                        });
                    }
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(responses.ToString(), Encoding.UTF8, "application/json")
                    };
                });
            var client = new HttpClient(mockHttp)
            {
                BaseAddress = new Uri($"https://{Ip}")
            };
            TestHandler = new ApiHttpClientRequestHandler(client, ApiRequestFactory, ApiResponseChecker, ApiRequestSplitter);
            var vars = new List<string> { "\"DB\".\"A\"", "\"DB\".\"B\"", "\"DB\".\"C\"" };

            var handler = new ApiPlcProgramHandler(TestHandler, ApiRequestFactory);
            var parent = new ApiPlcProgramData { Name = "DB" };
            var data = new[] { "A", "B", "C" }.Select(name => new ApiPlcProgramData
            {
                Name = name,
                Parents = new List<ApiPlcProgramData> { parent }
            });
            var response = useData
                ? (synchronous
                    ? handler.PlcProgramBulkRead(data, ApiPlcDataRepresentation.Raw)
                    : await handler.PlcProgramBulkReadAsync(data, ApiPlcDataRepresentation.Raw))
                : (synchronous
                    ? handler.PlcProgramBulkRead(vars, ApiPlcDataRepresentation.Raw)
                    : await handler.PlcProgramBulkReadAsync(vars, ApiPlcDataRepresentation.Raw));

            Assert.That(response.SuccessfulResponses.Count(), Is.EqualTo(vars.Count));
            Assert.That(requestBody, Does.Contain("\"method\":\"PlcProgram.Read\""));
            Assert.That(requestBody, Does.Contain("\"var\":\"\\\"DB\\\".\\\"A\\\"\""));
            Assert.That(requestBody, Does.Contain("\"var\":\"\\\"DB\\\".\\\"B\\\"\""));
            Assert.That(requestBody, Does.Contain("\"var\":\"\\\"DB\\\".\\\"C\\\"\""));
            var requests = JArray.Parse(requestBody);
            Assert.That(requests.Select(request => (string)request["id"]).Distinct().Count(), Is.EqualTo(vars.Count));
            Assert.That(requests.All(request => (string)request["params"]["mode"] == "raw"), Is.True);
        }

        [Test]
        public async Task PlcProgramBulkReadAsync_EmptyInputs_ReturnsEmptyResponsesWithoutSending()
        {
            var mockHttp = new MockHttpMessageHandler();
            var client = new HttpClient(mockHttp) { BaseAddress = new Uri($"https://{Ip}") };
            var requestHandler = new ApiHttpClientRequestHandler(client, ApiRequestFactory, ApiResponseChecker, ApiRequestSplitter);
            var handler = new ApiPlcProgramHandler(requestHandler, ApiRequestFactory);

            var namesResponse = await handler.PlcProgramBulkReadAsync(Array.Empty<string>());
            var dataResponse = await handler.PlcProgramBulkReadAsync(Array.Empty<ApiPlcProgramData>());

            Assert.That(namesResponse.SuccessfulResponses, Is.Empty);
            Assert.That(dataResponse.SuccessfulResponses, Is.Empty);
        }
    }
}
