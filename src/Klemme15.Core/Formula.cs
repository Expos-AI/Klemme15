// Klemme15: open-source BMW diagnostics
// Copyright (C) 2026 Kindric Castro
//
// This program is free software: you can redistribute it and/or modify it under the terms of the GNU General
// Public License as published by the Free Software Foundation, either version 3 of the License, or (at your
// option) any later version. This program is distributed in the hope that it will be useful, but WITHOUT ANY
// WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
// General Public License for more details. You should have received a copy of the GNU General Public License
// along with this program. If not, see <https://www.gnu.org/licenses/>.
//
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;

namespace Klemme15.Core;

/// <summary>
/// A value an owner works out from other live values, like an air-fuel ratio from lambda ({Lambda} * 14.7) or boost
/// from two pressures ({Intake manifold pressure} - {Barometric pressure}). Other values are named in braces, exactly
/// as the Live data page shows them. Numbers, + - * / ^, brackets and abs, min, max, round, sqrt, avg are allowed;
/// nothing else, so a formula from someone else can't do anything but arithmetic.
/// </summary>
public sealed class Formula
{
    private readonly Node _root;

    public string Text { get; }

    /// <summary>The values this formula reads, by the name in braces.</summary>
    public IReadOnlyList<string> References { get; }

    private Formula(string text, Node root, IReadOnlyList<string> references)
    {
        Text = text;
        _root = root;
        References = references;
    }

    /// <summary>Reads a formula. Throws <see cref="FormatException"/> saying, in plain words, what's wrong with it.</summary>
    public static Formula Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new FormatException(CoreText.T("The formula is empty."));
        if (text.Length > 500) throw new FormatException(CoreText.T("That formula is too long (500 characters at most)."));
        var parser = new Parser(text);
        var root = parser.Expression();
        parser.SkipSpace();
        if (!parser.AtEnd) throw new FormatException(CoreText.F($"Klemme15 didn't understand the formula from \"{text[parser.Position..]}\"."));
        return new Formula(text.Trim(), root, parser.References.Distinct(StringComparer.OrdinalIgnoreCase).ToList());
    }

    /// <summary>The result, or null when a value it needs has no reading yet or the result isn't a number (dividing by zero).</summary>
    public double? Evaluate(Func<string, double?> valueOf)
    {
        var result = _root.Eval(valueOf);
        return result is { } r && double.IsFinite(r) ? r : null;
    }

    private abstract record Node
    {
        public abstract double? Eval(Func<string, double?> valueOf);
    }

    private sealed record Number(double Value) : Node
    {
        public override double? Eval(Func<string, double?> valueOf) => Value;
    }

    private sealed record Reference(string Name) : Node
    {
        public override double? Eval(Func<string, double?> valueOf) => valueOf(Name);
    }

    private sealed record Negate(Node Inner) : Node
    {
        public override double? Eval(Func<string, double?> valueOf) => -Inner.Eval(valueOf);
    }

    private sealed record Binary(char Op, Node Left, Node Right) : Node
    {
        public override double? Eval(Func<string, double?> valueOf)
        {
            if (Left.Eval(valueOf) is not { } a || Right.Eval(valueOf) is not { } b) return null;
            return Op switch
            {
                '+' => a + b,
                '-' => a - b,
                '*' => a * b,
                '/' => b == 0 ? null : a / b,
                '^' => Math.Pow(a, b),
                _ => null,
            };
        }
    }

    private sealed record Call(string Name, IReadOnlyList<Node> Args) : Node
    {
        public override double? Eval(Func<string, double?> valueOf)
        {
            var args = new double[Args.Count];
            for (var i = 0; i < args.Length; i++)
            {
                if (Args[i].Eval(valueOf) is not { } v) return null;
                args[i] = v;
            }
            return Name switch
            {
                "abs" => Math.Abs(args[0]),
                "sqrt" => args[0] < 0 ? null : Math.Sqrt(args[0]),
                "round" => Math.Round(args[0], args.Length > 1 ? (int)Math.Clamp(args[1], 0, 6) : 0, MidpointRounding.AwayFromZero),
                "min" => args.Min(),
                "max" => args.Max(),
                "avg" => args.Average(),
                _ => null,
            };
        }
    }

    private static readonly Dictionary<string, (int Min, int Max)> Functions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["abs"] = (1, 1), ["sqrt"] = (1, 1), ["round"] = (1, 2), ["min"] = (2, 16), ["max"] = (2, 16), ["avg"] = (1, 16),
    };

    private sealed class Parser(string text)
    {
        private int _depth;
        public int Position { get; private set; }
        public List<string> References { get; } = [];
        public bool AtEnd => Position >= text.Length;

        public void SkipSpace()
        {
            while (!AtEnd && char.IsWhiteSpace(text[Position])) Position++;
        }

        private bool Take(char c)
        {
            SkipSpace();
            if (AtEnd || text[Position] != c) return false;
            Position++;
            return true;
        }

        public Node Expression()
        {
            if (++_depth > 50) throw new FormatException(CoreText.T("That formula has too many brackets inside each other."));
            var node = Term();
            while (true)
            {
                if (Take('+')) node = new Binary('+', node, Term());
                else if (Take('-')) node = new Binary('-', node, Term());
                else break;
            }
            _depth--;
            return node;
        }

        private Node Term()
        {
            var node = Power();
            while (true)
            {
                if (Take('*')) node = new Binary('*', node, Power());
                else if (Take('/')) node = new Binary('/', node, Power());
                else break;
            }
            return node;
        }

        private Node Power()
        {
            var node = Unary();
            return Take('^') ? new Binary('^', node, Power()) : node;
        }

        private Node Unary()
        {
            if (Take('-')) return new Negate(Unary());
            if (Take('+')) return Unary();
            return Primary();
        }

        private Node Primary()
        {
            SkipSpace();
            if (AtEnd) throw new FormatException(CoreText.F($"The formula ends too early: a number, a {"{" + CoreText.T("value") + "}"} or a bracket is missing at the end."));
            var c = text[Position];
            if (c == '(')
            {
                Position++;
                var inner = Expression();
                if (!Take(')')) throw new FormatException(CoreText.T("A closing bracket ) is missing."));
                return inner;
            }
            if (c == '{')
            {
                var end = text.IndexOf('}', Position + 1);
                if (end < 0) throw new FormatException(CoreText.T("A closing brace } is missing after a value's name."));
                var name = text[(Position + 1)..end].Trim();
                if (name.Length == 0) throw new FormatException(CoreText.F($"There's an empty {"{}"} in the formula: put a value's name inside, like {"{" + CoreText.T("Engine speed") + "}"}."));
                Position = end + 1;
                References.Add(name);
                return new Reference(name);
            }
            if (char.IsDigit(c) || c == '.')
            {
                var start = Position;
                while (!AtEnd && (char.IsDigit(text[Position]) || text[Position] == '.')) Position++;
                if (!double.TryParse(text[start..Position], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
                    throw new FormatException(CoreText.F($"\"{text[start..Position]}\" isn't a number (use a point for decimals, like 14.7)."));
                return new Number(value);
            }
            if (char.IsLetter(c))
            {
                var start = Position;
                while (!AtEnd && char.IsLetter(text[Position])) Position++;
                var name = text[start..Position].ToLowerInvariant();
                if (!Functions.TryGetValue(name, out var count))
                    throw new FormatException(CoreText.F($"\"{text[start..Position]}\" isn't something a formula can use. Put a value's name in braces, like {"{" + text[start..Position] + "}"}, or use abs, min, max, round, sqrt or avg."));
                if (!Take('(')) throw new FormatException(CoreText.F($"{name} needs brackets, like {name}(...)."));
                var args = new List<Node> { Expression() };
                while (Take(',')) args.Add(Expression());
                if (!Take(')')) throw new FormatException(CoreText.F($"A closing bracket ) is missing after {name}(...)."));
                if (args.Count < count.Min || args.Count > count.Max)
                    throw new FormatException(count.Min == count.Max
                        ? CoreText.F($"{name} takes {count.Min} value.")
                        : CoreText.F($"{name} takes {count.Min} to {count.Max} values."));
                return new Call(name, args);
            }
            throw new FormatException(CoreText.F($"Klemme15 didn't understand \"{c}\" in the formula."));
        }
    }
}
