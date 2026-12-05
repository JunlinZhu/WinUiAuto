using System.Globalization;
using System.Text.Json;
using WinUiAutomation.Runtime;

namespace Calculator;

public sealed record ComposedExpression(string Expression, decimal ExpectedResult, AutomationSkill Skill);

public static class SkillComposer
{
    private static readonly Dictionary<char, string> ButtonIds = new()
    {
        ['0'] = "num0Button", ['1'] = "num1Button", ['2'] = "num2Button",
        ['3'] = "num3Button", ['4'] = "num4Button", ['5'] = "num5Button",
        ['6'] = "num6Button", ['7'] = "num7Button", ['8'] = "num8Button",
        ['9'] = "num9Button", ['.'] = "decimalSeparatorButton",
        ['+'] = "plusButton", ['-'] = "minusButton", ['*'] = "multiplyButton",
        ['/'] = "divideButton", ['('] = "openParenthesisButton", [')'] = "closeParenthesisButton"
    };

    public static ComposedExpression Compose(string expression, AutomationSkill library)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expression);
        if (expression.Length > 256)
            throw new ArgumentException("Expressions are limited to 256 characters.", nameof(expression));

        var parser = new ExpressionParser(expression);
        decimal expected = parser.Parse();
        string normalized = parser.Normalized;
        var controls = new Dictionary<string, AutomationSkillTask>(StringComparer.Ordinal);
        int firstOperand = -1;
        for (int i = 0; i < library.Tasks.Count; i++)
        {
            AutomationSkillTask task = library.Tasks[i];
            string? id = LeafId(task);
            if (id is null || !IsCalculatorTarget(task))
                continue;
            if (id.StartsWith("num", StringComparison.Ordinal) && id.EndsWith("Button", StringComparison.Ordinal) && firstOperand < 0)
                firstOperand = i;
            if (task.Action is AutomationTaskAction.LeftClick or AutomationTaskAction.MouseHover)
            {
                AutomationSkillTask clickTask = task.Action == AutomationTaskAction.LeftClick
                    ? task
                    : task with { Action = AutomationTaskAction.LeftClick };
                if (task.Action == AutomationTaskAction.LeftClick || !controls.ContainsKey(id))
                    controls[id] = clickTask;
            }
        }

        if (firstOperand < 0)
            throw new InvalidDataException("The library must contain a recorded Calculator digit button preceded by any required startup/mode-selection tasks.");

        var required = parser.ButtonSequence.Append("equalButton").Distinct().ToArray();
        string[] missing = required.Where(id => !controls.ContainsKey(id)).ToArray();
        if (missing.Length != 0)
            throw new InvalidDataException($"Record these Calculator controls in the node-path library first: {string.Join(", ", missing)}. Paths will not be invented.");

        var tasks = library.Tasks.Take(firstOperand).ToList();
        if (controls.TryGetValue("clearButton", out AutomationSkillTask? clear))
            tasks.Add(clear with { DelayBeforeMilliseconds = 250 });
        foreach (string buttonId in parser.ButtonSequence)
            tasks.Add(controls[buttonId] with { DelayBeforeMilliseconds = 250 });
        tasks.Add(controls["equalButton"] with { DelayBeforeMilliseconds = 250 });

        var skill = new AutomationSkill
        {
            Name = $"Calculator: {normalized}",
            Description = $"Evaluate {normalized}. Decimal reference result: {expected.ToString(CultureInfo.InvariantCulture)}. Studio does not verify the displayed result.",
            Tasks = tasks
        };
        _ = AutomationSkillJson.Serialize(skill);
        return new ComposedExpression(normalized, expected, skill);
    }

    private static string? LeafId(AutomationSkillTask task)
    {
        if (task.Target is not JsonElement target || target.GetArrayLength() == 0)
            return null;
        JsonElement leaf = target[target.GetArrayLength() - 1];
        return leaf.TryGetProperty("automationId", out JsonElement id) ? id.GetString() : null;
    }

    private static bool IsCalculatorTarget(AutomationSkillTask task) => task.Target is JsonElement target &&
        target.EnumerateArray().Any(node =>
            node.TryGetProperty("controlType", out JsonElement type) && type.GetString() == "Window" &&
            node.TryGetProperty("name", out JsonElement name) && name.GetString() == "Calculator");

    private sealed class ExpressionParser
    {
        private readonly string text;
        private int position;
        public string Normalized { get; private set; } = string.Empty;
        public List<string> ButtonSequence { get; } = new();

        public ExpressionParser(string text) => this.text = text;

        public decimal Parse()
        {
            decimal result = Sum();
            SkipSpace();
            if (position != text.Length)
                throw new FormatException($"Unexpected character at position {position + 1}. Use numbers, +, -, *, /, parentheses, log(...), and sqrt(...); unary signs are not supported.");
            Normalized = string.Concat(text.Where(character => !char.IsWhiteSpace(character)));
            return result;
        }

        private decimal Sum()
        {
            decimal result = Product();
            while (true)
            {
                if (Take('+'))
                {
                    ButtonSequence.Add(ButtonIds['+']);
                    result += Product();
                }
                else if (Take('-'))
                {
                    ButtonSequence.Add(ButtonIds['-']);
                    result -= Product();
                }
                else return result;
            }
        }

        private decimal Product()
        {
            decimal result = Operand();
            while (true)
            {
                if (Take('*'))
                {
                    ButtonSequence.Add(ButtonIds['*']);
                    result *= Operand();
                }
                else if (Take('/'))
                {
                    ButtonSequence.Add(ButtonIds['/']);
                    result /= Operand();
                }
                else return result;
            }
        }

        private decimal Operand()
        {
            if (TakeWord("sqrt"))
            {
                if (!Take('(')) throw new FormatException("The square root must use sqrt(expression).");
                ButtonSequence.Add("squareRootButton");
                decimal argument = Sum();
                if (!Take(')')) throw new FormatException("Missing closing parenthesis for sqrt().");
                if (argument < 0)
                    throw new ArgumentOutOfRangeException(nameof(argument), "The square root requires a nonnegative argument.");
                return (decimal)Math.Sqrt((double)argument);
            }

            if (TakeWord("log"))
            {
                if (!Take('(')) throw new FormatException("The base-10 logarithm must use log(expression).");
                ButtonSequence.Add("logBase10Button");
                decimal argument = Sum();
                if (!Take(')')) throw new FormatException("Missing closing parenthesis for log().");
                if (argument <= 0)
                    throw new ArgumentOutOfRangeException(nameof(argument), "The base-10 logarithm requires a positive argument.");
                return (decimal)Math.Log10((double)argument);
            }

            if (Take('('))
            {
                ButtonSequence.Add("openParenthesisButton");
                decimal result = Sum();
                if (!Take(')')) throw new FormatException("Missing closing parenthesis.");
                ButtonSequence.Add("closeParenthesisButton");
                return result;
            }
            SkipSpace();
            int start = position;
            while (position < text.Length && text[position] is >= '0' and <= '9') position++;
            if (position == start) throw new FormatException($"Expected a number at position {position + 1}.");
            if (position < text.Length && text[position] == '.')
            {
                position++;
                int decimalStart = position;
                while (position < text.Length && text[position] is >= '0' and <= '9') position++;
                if (position == decimalStart) throw new FormatException("A decimal point must be followed by digits.");
            }
            foreach (char character in text[start..position])
                ButtonSequence.Add(ButtonIds[character]);
            return decimal.Parse(text[start..position], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        }

        private bool TakeWord(string word)
        {
            SkipSpace();
            if (!text.AsSpan(position).StartsWith(word, StringComparison.OrdinalIgnoreCase))
                return false;
            int end = position + word.Length;
            if (end < text.Length && char.IsLetterOrDigit(text[end]))
                return false;
            position = end;
            return true;
        }

        private bool Take(char character)
        {
            SkipSpace();
            if (position >= text.Length || text[position] != character) return false;
            position++;
            return true;
        }

        private void SkipSpace()
        {
            while (position < text.Length && char.IsWhiteSpace(text[position])) position++;
        }
    }
}