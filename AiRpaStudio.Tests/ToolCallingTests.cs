using System;

using System.Collections.Generic;

using System.Linq;

using System.Threading.Tasks;

using Newtonsoft.Json.Linq;

using NUnit.Framework;

using Agent.Core.AgentTools;

using RPA.Shared.AgentTools;

using AgentTool = RPA.Shared.AgentTools.AgentTool;

using AgentToolRegistry = RPA.Shared.AgentTools.AgentToolRegistry;

using IAgentTool = RPA.Shared.AgentTools.IAgentTool;

using AgentPromptBuilder = RPA.Shared.AgentTools.AgentPromptBuilder;

using AgentRunner = RPA.Shared.AgentTools.AgentRunner;

using AgentRunResult = RPA.Shared.AgentTools.AgentRunResult;

using AgentToolCall = RPA.Shared.AgentTools.AgentToolCall;

using ToolSchemaConverter = RPA.Shared.AgentTools.ToolSchemaConverter;

using PromptDefaults = RPA.Shared.Services.PromptDefaults;

using PromptPaths = RPA.Shared.Services.PromptPaths;

using Agent.Core.Models;

using RPA.Shared.Models;

using Agent.Core.Services;

using RPA.Shared.Services;



namespace AiRpaStudio.Tests

{

    [TestFixture]

    public class ToolSchemaConverterTests

    {

        [Test]

        public void ToOpenAiSchema_SimpleTypes_ProducesJsonSchema()

        {

            var schema = ToolSchemaConverter.ToOpenAiSchema("{\"path\":\"string\",\"count\":\"integer\"}");



            Assert.That(schema["type"].Value<string>(), Is.EqualTo("object"));

            Assert.That(schema["properties"]["path"]["type"].Value<string>(), Is.EqualTo("string"));

            Assert.That(schema["properties"]["count"]["type"].Value<string>(), Is.EqualTo("integer"));

            Assert.That(schema["required"].Values<string>().Contains("path"), Is.True);

            Assert.That(schema["required"].Values<string>().Contains("count"), Is.True);

        }



        [Test]

        public void ToOpenAiSchema_Empty_ProducesEmptyObjectSchema()

        {

            var schema = ToolSchemaConverter.ToOpenAiSchema("{}");



            Assert.That(schema["type"].Value<string>(), Is.EqualTo("object"));

            Assert.That(schema["properties"], Is.Not.Null);

        }



        [Test]

        public void ToOpenAiSchema_EnumLike_ProducesStringEnum()

        {

            var schema = ToolSchemaConverter.ToOpenAiSchema("{\"mode\":\"override|continue\"}");



            Assert.That(schema["properties"]["mode"]["type"].Value<string>(), Is.EqualTo("string"));

            Assert.That(schema["properties"]["mode"]["enum"].Values<string>(),

                Is.EquivalentTo(new[] { "override", "continue" }));

        }



        [Test]

        public void BuildToolDefinitions_FiltersByMode()

        {

            var registry = new AgentToolRegistry();

            registry.Register(new AgentTool("read", "r", "{\"path\":\"string\"}", false, (a, c) => Task.FromResult("r")));

            registry.Register(new AgentTool("write", "w", "{}", true, (a, c) => Task.FromResult("w")));



            var plan = ToolSchemaConverter.BuildToolDefinitions(registry, AgentMode.Plan);

            var act = ToolSchemaConverter.BuildToolDefinitions(registry, AgentMode.Act);



            Assert.That(plan.Count, Is.EqualTo(1));

            Assert.That(plan[0].Name, Is.EqualTo("read"));

            Assert.That(act.Count, Is.EqualTo(2));

        }

    }

}