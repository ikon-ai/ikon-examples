/// <summary>A sum with names in it, such as "left * left_at". An AI writes some of them, and they can do nothing but arithmetic.</summary>
/// <param name="Tokens">In postfix order, so that the browser works it out with a small loop and needs no parser of its own.</param>
public sealed record Formula(IReadOnlyList<string> Tokens)
{
    private const int Longest = 400;

    /// <summary>The functions and how many values each takes. The browser's formula.ts has the same ones.</summary>
    private static readonly Dictionary<string, int> Functions = new()
    {
        ["sin"] = 1, ["cos"] = 1, ["tan"] = 1, ["asin"] = 1, ["acos"] = 1, ["atan"] = 1, ["atan2"] = 2, ["sqrt"] = 1, ["abs"] = 1, ["exp"] = 1, ["ln"] = 1, ["log10"] = 1,
        ["floor"] = 1, ["ceil"] = 1, ["round"] = 1, ["sign"] = 1, ["min"] = 2, ["max"] = 2, ["hypot"] = 2, ["mod"] = 2, ["clamp"] = 3, ["deg"] = 1, ["rad"] = 1,
    };

    private static readonly Dictionary<string, int> Strength = new() { ["?"] = 1, [":"] = 1, ["=="] = 2, ["<"] = 3, [">"] = 3, ["<="] = 3, [">="] = 3, ["+"] = 4, ["-"] = 4, ["*"] = 5, ["/"] = 5, ["%"] = 5, ["^"] = 7 };

    public IEnumerable<string> Names => Tokens.Where(IsName).Distinct();

    private static bool IsName(string token) => (char.IsLetter(token[0]) || token[0] == '_') && !Functions.ContainsKey(token) && token != "neg";

    /// <exception cref="FormatException">The text is not a formula. The message says why.</exception>
    public static Formula Parse(string text)
    {
        if (text.Length > Longest)
        {
            throw new FormatException($"A formula has at most {Longest} characters");
        }

        var parser = new Parser(Regex.Matches(text, @"\d+\.?\d*(?:[eE][+-]?\d+)?|\.\d+|[A-Za-z_]\w*|==|<=|>=|[-+*/%^()<>?:,]|\S").Select(m => m.Value).ToList(), text);
        return new Formula(parser.Whole());
    }

    /// <summary>The same formula with another one in place of a name.</summary>
    public Formula With(string name, Formula value) => new([.. Tokens.SelectMany(t => t == name ? value.Tokens : [t])]);

    /// <returns>The value, which may be infinite or not a number.</returns>
    /// <exception cref="FormatException">A name has no value.</exception>
    public double Value(IReadOnlyDictionary<string, double> names)
    {
        var stack = new Stack<double>();

        foreach (var token in Tokens)
        {
            if (char.IsDigit(token[0]) || token[0] == '.')
            {
                stack.Push(double.Parse(token, CultureInfo.InvariantCulture));
            }
            else if (IsName(token))
            {
                stack.Push(names.TryGetValue(token, out var value) ? value : token switch
                {
                    "pi" => Math.PI,
                    "e" => Math.E,
                    _ => throw new FormatException($"Nothing is called {token}"),
                });
            }
            else
            {
                Apply(token, stack);
            }
        }

        return stack.Pop();
    }

    private static void Apply(string token, Stack<double> stack)
    {
        if (token is "?")
        {
            var (no, yes, test) = (stack.Pop(), stack.Pop(), stack.Pop());
            stack.Push(test != 0 ? yes : no);
            return;
        }

        if (token == "clamp")
        {
            var (high, low, x) = (stack.Pop(), stack.Pop(), stack.Pop());
            stack.Push(Math.Min(high, Math.Max(low, x)));
            return;
        }

        var b = stack.Pop();

        if (token == "neg" || (Functions.TryGetValue(token, out var takes) && takes == 1))
        {
            stack.Push(token switch
            {
                "neg" => -b,
                "sin" => Math.Sin(b),
                "cos" => Math.Cos(b),
                "tan" => Math.Tan(b),
                "asin" => Math.Asin(b),
                "acos" => Math.Acos(b),
                "atan" => Math.Atan(b),
                "sqrt" => Math.Sqrt(b),
                "abs" => Math.Abs(b),
                "exp" => Math.Exp(b),
                "ln" => Math.Log(b),
                "log10" => Math.Log10(b),
                "floor" => Math.Floor(b),
                "ceil" => Math.Ceiling(b),
                "round" => Math.Floor(b + 0.5),
                "sign" => double.IsNaN(b) ? b : Math.Sign(b),
                "deg" => b * 180 / Math.PI,
                _ => b * Math.PI / 180,
            });
            return;
        }

        var a = stack.Pop();
        stack.Push(token switch
        {
            "+" => a + b,
            "-" => a - b,
            "*" => a * b,
            "/" => a / b,
            "%" => a % b,
            "^" => Math.Pow(a, b),
            "==" => a == b ? 1 : 0,
            "<" => a < b ? 1 : 0,
            ">" => a > b ? 1 : 0,
            "<=" => a <= b ? 1 : 0,
            ">=" => a >= b ? 1 : 0,
            "atan2" => Math.Atan2(a, b),
            "min" => Math.Min(a, b),
            "max" => Math.Max(a, b),
            "hypot" => Math.Sqrt((a * a) + (b * b)),
            _ => a - (b * Math.Floor(a / b)),
        });
    }

    private sealed class Parser(List<string> tokens, string text)
    {
        private readonly List<string> _out = [];
        private int _at;
        private int _depth;

        private string Next => _at < tokens.Count ? tokens[_at] : "";

        public List<string> Whole()
        {
            Part(0);
            return _at == tokens.Count ? _out : throw Wrong($"did not expect {Next}");
        }

        private FormatException Wrong(string why) => new($"\"{text}\" is not a formula: {why}");

        private void Expect(string token)
        {
            if (Next != token)
            {
                throw Wrong($"expected {token}");
            }

            _at++;
        }

        private void Part(int weakest)
        {
            if (++_depth > 40)
            {
                throw Wrong("too deep");
            }

            One();

            while (Strength.TryGetValue(Next, out var strength) && Next != ":" && strength >= weakest)
            {
                var sign = tokens[_at++];

                if (sign == "?")
                {
                    Part(0);
                    Expect(":");
                    Part(strength);
                }
                else
                {
                    // 2^3^2 is worked out from the right, and everything else from the left
                    Part(sign == "^" ? strength : strength + 1);
                }

                _out.Add(sign);
            }

            _depth--;
        }

        private void One()
        {
            var token = Next;
            _at++;

            if (token.Length == 0)
            {
                throw Wrong("something is missing");
            }

            if (token is "-" or "+")
            {
                Part(6);

                if (token == "-")
                {
                    _out.Add("neg");
                }
            }
            else if (token == "(")
            {
                Part(0);
                Expect(")");
            }
            else if (Functions.TryGetValue(token, out var takes))
            {
                Expect("(");

                for (var i = 0; i < takes; i++)
                {
                    if (i > 0)
                    {
                        Expect(",");
                    }

                    Part(0);
                }

                Expect(")");
                _out.Add(token);
            }
            else if (char.IsLetterOrDigit(token[0]) || token[0] is '.' or '_')
            {
                _out.Add(token);
            }
            else
            {
                throw Wrong($"did not expect {token}");
            }
        }
    }
}
