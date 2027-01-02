using System.Globalization;

namespace Ikon.App.Reframe.Test;

/// <summary>Evaluates the part of ffmpeg's expression language the crop uses.</summary>
internal ref struct Expression
{
    private readonly ReadOnlySpan<char> _text;
    private readonly double _t;
    private int _at;

    private Expression(string text, double t)
    {
        _text = text;
        _t = t;
    }

    public static double Evaluate(string text, double t)
    {
        var expression = new Expression(text, t);
        double value = expression.Sum();
        Assert.Equal(text.Length, expression._at);
        return value;
    }

    private double Sum()
    {
        double value = Product();

        while (_at < _text.Length && _text[_at] is '+' or '-')
        {
            value += _text[_at++] == '+' ? Product() : -Product();
        }

        return value;
    }

    private double Product()
    {
        double value = Factor();

        while (_at < _text.Length && _text[_at] is '*' or '/')
        {
            value = _text[_at++] == '*' ? value * Factor() : value / Factor();
        }

        return value;
    }

    private double Factor()
    {
        if (_text[_at] == '-')
        {
            _at++;
            return -Factor();
        }

        if (_text[_at] == '(')
        {
            _at++;
            double inner = Sum();
            _at++;
            return inner;
        }

        int start = _at;

        while (_at < _text.Length && (char.IsLetterOrDigit(_text[_at]) || _text[_at] == '.'))
        {
            _at++;
        }

        string word = _text[start.._at].ToString();

        if (word == "t")
        {
            return _t;
        }

        if (char.IsDigit(word[0]))
        {
            return double.Parse(word, CultureInfo.InvariantCulture);
        }

        var arguments = new List<double>();

        do
        {
            _at++;
            arguments.Add(Sum());
        }
        while (_text[_at] == ',');

        _at++;

        return word switch
        {
            "if" => arguments[0] != 0 ? arguments[1] : arguments[2],
            "lt" => arguments[0] < arguments[1] ? 1 : 0,
            "min" => Math.Min(arguments[0], arguments[1]),
            "max" => Math.Max(arguments[0], arguments[1]),
            _ => throw new NotSupportedException(word),
        };
    }
}
