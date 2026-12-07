// Copyright (c) 2026, Siemens AG
//
// SPDX-License-Identifier: MIT
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Siemens.Simatic.S7.Webserver.API.Enums;
using Siemens.Simatic.S7.Webserver.API.Services.PlcProgram;
using Siemens.Simatic.S7.Webserver.API.Services.RequestHandling;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Webserver.API.UnitTests
{
    public class ApiPlcProgramHandlerTests : Base
    {
        [Test]
        public async Task PlcProgramBrowseByPathAsync_BuildsMetadataRichParentChain()
        {
            var path = "\"DB\".\"Struct.With.Dot\".\"Value\"";
            var browseResults = new Dictionary<string, JObject>
            {
                ["\"DB\""] = JObject.Parse("{\"name\":\"DB\",\"has_children\":true,\"db_number\":1,\"datatype\":\"datablock\"}"),
                ["\"DB\".\"Struct.With.Dot\""] = JObject.Parse("{\"name\":\"Struct.With.Dot\",\"has_children\":true,\"db_number\":1,\"datatype\":\"struct\"}"),
                [path] = JObject.Parse("{\"name\":\"Value\",\"db_number\":1,\"datatype\":\"int\"}")
            };
            var httpHandler = new BrowseByPathHttpMessageHandler(browseResults);
            var pathHandler = CreatePathHandler(httpHandler);

            var result = await pathHandler.PlcProgramBrowseByPathAsync(path);

            Assert.That(result.Name, Is.EqualTo("Value"));
            Assert.That(result.Datatype, Is.EqualTo(ApiPlcProgramDataType.Int));
            Assert.That(result.GetVarNameForMethods(), Is.EqualTo(path));
            Assert.That(result.Parents.Select(parent => parent.Name), Is.EqualTo(new[] { "DB", "Struct.With.Dot" }));
            Assert.That(result.Parents[0].Children[0], Is.SameAs(result.Parents[1]));
            Assert.That(result.Parents[1].Children[0], Is.SameAs(result));
            Assert.That(httpHandler.RequestedPaths, Is.EquivalentTo(browseResults.Keys));
        }

        [Test]
        public async Task PlcProgramBrowseByPathAsync_SelectsIndexedArrayElement()
        {
            const string path = "\"DB\".\"Numbers\"[1]";
            var browseResults = new Dictionary<string, JObject>
            {
                ["\"DB\""] = JObject.Parse("{\"name\":\"DB\",\"has_children\":true,\"db_number\":1,\"datatype\":\"datablock\"}"),
                [path] = JObject.Parse("{\"name\":\"Numbers\",\"db_number\":1,\"datatype\":\"int\",\"array_dimensions\":[{\"start_index\":0,\"count\":3}]}")
            };
            var pathHandler = CreatePathHandler(new BrowseByPathHttpMessageHandler(browseResults));

            var result = await pathHandler.PlcProgramBrowseByPathAsync(path);

            Assert.That(result.Name, Is.EqualTo("Numbers[1]"));
            Assert.That(result.IsArrayElement, Is.True);
            Assert.That(result.GetVarNameForMethods(), Is.EqualTo(path));
            Assert.That(result.Parents.Select(parent => parent.Name), Is.EqualTo(new[] { "DB" }));
            Assert.That(result.Parents[0].Children[0], Is.SameAs(result));
        }

        [Test]
        public void PlcProgramBrowseByPathAsync_RejectsMalformedPath()
        {
            var pathHandler = CreatePathHandler(new BrowseByPathHttpMessageHandler(new Dictionary<string, JObject>()));

            Assert.ThrowsAsync<ArgumentException>(async () =>
                await pathHandler.PlcProgramBrowseByPathAsync("\"DB\".\"Unclosed"));
        }

        private IApiPlcProgramHandler CreatePathHandler(HttpMessageHandler httpHandler)
        {
            var client = new HttpClient(httpHandler)
            {
                BaseAddress = new Uri($"https://{Ip}")
            };
            TestHandler = new ApiHttpClientRequestHandler(client, ApiRequestFactory, ApiResponseChecker, ApiRequestSplitter);
            return new ApiPlcProgramHandler(TestHandler, ApiRequestFactory);
        }

        private sealed class BrowseByPathHttpMessageHandler : HttpMessageHandler
        {
            private readonly IDictionary<string, JObject> _browseResults;

            public List<string> RequestedPaths { get; } = new List<string>();

            public BrowseByPathHttpMessageHandler(IDictionary<string, JObject> browseResults)
            {
                _browseResults = browseResults;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var requestToken = JToken.Parse(await request.Content.ReadAsStringAsync().ConfigureAwait(false));
                var requests = requestToken is JArray requestArray
                    ? requestArray.OfType<JObject>()
                    : new[] { (JObject)requestToken };
                var responses = new JArray();

                foreach (var apiRequest in requests.Reverse())
                {
                    var path = (string)apiRequest["params"]["var"];
                    RequestedPaths.Add(path);
                    responses.Add(new JObject
                    {
                        ["jsonrpc"] = "2.0",
                        ["id"] = (string)apiRequest["id"],
                        ["result"] = new JArray(_browseResults[path].DeepClone())
                    });
                }

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(responses.ToString(), Encoding.UTF8, "application/json")
                };
            }
        }
    }
}
