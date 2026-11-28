using System.Activities;
using ExternalTestCalc;

namespace Activities.ExternalActivitiyTest
{
    public sealed class TestLoadActivityAndRefs : CodeActivity
    {
        public InArgument<double> Left { get; set; }

        public InArgument<double> Right { get; set; }

        public OutArgument<string> Result { get; set; }

        protected override void Execute(CodeActivityContext context)
        {
            double left = context.GetValue(this.Left);
            double right = context.GetValue(this.Right);

            // Каждая операция живёт в отдельной транзитивной зависимости калькулятора.
            double add = Calculator.Compute(left, right, "+");
            double sub = Calculator.Compute(left, right, "-");
            double mul = Calculator.Compute(left, right, "*");
            double div = Calculator.Compute(left, right, "/");

            this.Result.Set(context, $"add={add};sub={sub};mul={mul};div={div}");
        }
    }
}
