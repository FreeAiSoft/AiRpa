using System;
using ExternalTestAdd;
using ExternalTestSubtract;
using ExternalTestMultiply;
using ExternalTestDivide;

namespace ExternalTestCalc
{
    public static class Calculator
    {
        public static double Compute(double left, double right, string operation)
        {
            switch (operation)
            {
                case "+": return AddOperation.Apply(left, right);
                case "-": return SubtractOperation.Apply(left, right);
                case "*": return MultiplyOperation.Apply(left, right);
                case "/": return DivideOperation.Apply(left, right);
                default: throw new ArgumentException("Неизвестная операция: " + operation);
            }
        }
    }
}
