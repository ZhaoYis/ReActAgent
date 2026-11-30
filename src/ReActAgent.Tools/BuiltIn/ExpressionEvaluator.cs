using System.Globalization;

namespace ReActAgent.Tools.BuiltIn;

/// <summary>
/// 计算器工具使用的算术表达式求值器。
/// </summary>
/// <remarks>
/// <para>这是一个递归下降解析器，只支持算术运算：<c>+ - * / % ^</c> 与括号。</para>
/// <para>刻意不使用 <c>eval</c> 或反射调用：计算器工具的参数直接来自模型输出，
/// 属于不可信输入，必须在沙箱化的表达式能力内求值。</para>
/// </remarks>
internal sealed class ExpressionEvaluator
{
    private const int MaxLength = 512;

    private readonly string _text;
    private int _position;

    private ExpressionEvaluator(string text)
    {
        _text = text;
    }

    /// <summary>
    /// 对算术表达式求值。
    /// </summary>
    /// <param name="expression">待求值的表达式。</param>
    /// <returns>表达式的数值结果。</returns>
    /// <exception cref="FormatException">表达式语法非法或超出长度限制时抛出。</exception>
    public static double Evaluate(string expression)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            throw new FormatException("表达式不能为空。");
        }

        if (expression.Length > MaxLength)
        {
            throw new FormatException($"表达式过长（{expression.Length} 字符），上限为 {MaxLength} 字符。");
        }

        var evaluator = new ExpressionEvaluator(expression);
        var result = evaluator.ParseExpression();

        evaluator.SkipWhitespace();
        if (evaluator._position < evaluator._text.Length)
        {
            throw new FormatException($"表达式在第 {evaluator._position + 1} 个字符处存在无法解析的内容。");
        }

        return result;
    }

    private double ParseExpression()
    {
        var value = ParseTerm();

        while (true)
        {
            SkipWhitespace();

            if (TryConsume('+'))
            {
                value += ParseTerm();
            }
            else if (TryConsume('-'))
            {
                value -= ParseTerm();
            }
            else
            {
                return value;
            }
        }
    }

    private double ParseTerm()
    {
        var value = ParseFactor();

        while (true)
        {
            SkipWhitespace();

            if (TryConsume('*'))
            {
                value *= ParseFactor();
            }
            else if (TryConsume('/'))
            {
                value /= ParseFactor();
            }
            else if (TryConsume('%'))
            {
                value %= ParseFactor();
            }
            else
            {
                return value;
            }
        }
    }

    private double ParseFactor()
    {
        var value = ParseUnary();
        SkipWhitespace();

        if (TryConsume('^'))
        {
            // 右结合：2^3^2 等于 2^(3^2)
            return Math.Pow(value, ParseFactor());
        }

        return value;
    }

    private double ParseUnary()
    {
        SkipWhitespace();

        if (TryConsume('-'))
        {
            return -ParseUnary();
        }

        if (TryConsume('+'))
        {
            return ParseUnary();
        }

        return ParsePrimary();
    }

    private double ParsePrimary()
    {
        SkipWhitespace();

        if (TryConsume('('))
        {
            var value = ParseExpression();
            SkipWhitespace();

            if (!TryConsume(')'))
            {
                throw new FormatException($"表达式缺少右括号，位置 {_position + 1}。");
            }

            return value;
        }

        return ParseNumber();
    }

    private double ParseNumber()
    {
        SkipWhitespace();
        var start = _position;

        while (_position < _text.Length && (char.IsAsciiDigit(_text[_position]) || _text[_position] == '.'))
        {
            _position++;
        }

        if (start == _position)
        {
            throw new FormatException($"表达式在第 {_position + 1} 个字符处缺少数字。");
        }

        var literal = _text[start.._position];

        if (!double.TryParse(literal, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            throw new FormatException($"无法解析的数字 '{literal}'。");
        }

        return value;
    }

    private bool TryConsume(char expected)
    {
        if (_position < _text.Length && _text[_position] == expected)
        {
            _position++;
            return true;
        }

        return false;
    }

    private void SkipWhitespace()
    {
        while (_position < _text.Length && char.IsWhiteSpace(_text[_position]))
        {
            _position++;
        }
    }
}
