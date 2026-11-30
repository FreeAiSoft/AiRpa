using System.Threading;

using System.Threading.Tasks;

using NUnit.Framework;

using Agent.Core.AgentTools;

using Agent.Core.Context;

using Agent.Core.Models;



namespace AiRpaStudio.Tests

{

    [TestFixture]

    public class SubAgentRunnerTests

    {

        [Test]

        public async Task RunAsync_ReturnsSubAgentFinalText()

        {

            var provider = new FakeAiProvider(

                new ChatResponse { Answer = "{\"action\":\"final\",\"text\":\"the report\"}" });

            var registry = new AgentToolRegistry();



            var text = await SubAgentRunner.RunAsync(

                provider, registry, AgentMode.Plan, ToolCallingMode.JsonChat, AgentPermissions.All,

                new ContextBudget { MaxIterations = 4 },

                m => "BASE",

                "Investigate auth",

                "Find how login works",

                CancellationToken.None);



            Assert.That(text, Is.EqualTo("the report"));

        }



        [Test]

        public async Task RunAsync_ExtendsSystemPromptWithInstructions()

        {

            var provider = new FakeAiProvider(

                new ChatResponse { Answer = "{\"action\":\"final\",\"text\":\"done\"}" });

            var registry = new AgentToolRegistry();



            await SubAgentRunner.RunAsync(

                provider, registry, AgentMode.Plan, ToolCallingMode.JsonChat, AgentPermissions.All,

                new ContextBudget { MaxIterations = 4 },

                m => "BASE",

                "BE CONCISE",

                "task",

                CancellationToken.None);



            var system = provider.LastSystem;

            Assert.That(system, Does.Contain("BASE"));

            Assert.That(system, Does.Contain("BE CONCISE"));



            var user = provider.Calls[0][0];

            Assert.That(user.Role, Is.EqualTo("user"));

            Assert.That(user.Content, Is.EqualTo("task"));

        }



        [Test]

        public void SubagentsPermission_IsPartOfAll_AndGatesRegistryFilter()

        {

            Assert.That((AgentPermissions.All & AgentPermissions.Subagents) != 0, Is.True);



            var registry = new AgentToolRegistry();

            registry.Register(new AgentTool("spawn_agent", "spawn", "{}", mutates: false,

                (a, c) => Task.FromResult("ok"), permission: AgentPermissions.Subagents));



            Assert.That(registry.ForMode(AgentMode.Act, AgentPermissions.ReadFiles).Count, Is.EqualTo(0));

            Assert.That(registry.ForMode(AgentMode.Act, AgentPermissions.Subagents).Count, Is.EqualTo(1));

        }

    }

}