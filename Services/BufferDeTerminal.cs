using System.Text;

namespace Netgatewaysaver.Services;

public sealed class BufferDeTerminal
{
    private enum Mode { Text, Esc, Csi, Osc, SkipOne }

    private const int MaxChars = 200_000;
    private const int TrimChars = 60_000;

    private readonly object _gate = new();
    private readonly StringBuilder _text = new();
    private readonly StringBuilder _args = new();
    private readonly Decoder _decoder = new UTF8Encoding(false).GetDecoder();

    private Mode _mode = Mode.Text;
    private int _lineStart;
    private int _cursor;

    public void Acrescentar(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty) return;

        var chars = new char[bytes.Length + 4];
        lock (_gate)
        {
            int count = _decoder.GetChars(bytes, chars, false);
            for (int i = 0; i < count; i++) ProcessarCaractere(chars[i]);
            ReduzirBuffer();
        }
    }

    public string ObterInstantaneo(int maxChars = 60_000)
    {
        lock (_gate)
        {
            return _text.Length > maxChars
                ? _text.ToString(_text.Length - maxChars, maxChars)
                : _text.ToString();
        }
    }

    public void Limpar()
    {
        lock (_gate)
        {
            _text.Clear();
            _args.Clear();
            _lineStart = _cursor = 0;
            _mode = Mode.Text;
        }
    }

    private void ProcessarCaractere(char c)
    {
        switch (_mode)
        {
            case Mode.Text:
                ProcessarTexto(c);
                break;

            case Mode.Esc:
                if (c == '[') { _mode = Mode.Csi; _args.Clear(); }
                else if (c == ']') _mode = Mode.Osc;
                else if (c is '(' or ')' or '*' or '+' or '#') _mode = Mode.SkipOne;
                else _mode = Mode.Text;
                break;

            case Mode.Csi:
                if (c is >= '0' and <= '?') _args.Append(c);
                else if (c is >= ' ' and <= '/') {                     }
                else
                {
                    if (c is >= '@' and <= '~') AplicarComandoCsi(c);
                    _mode = Mode.Text;
                }
                break;

            case Mode.Osc:
                if (c == '\a') _mode = Mode.Text;
                else if (c == '\x1B') _mode = Mode.Esc;
                break;

            case Mode.SkipOne:
                _mode = Mode.Text;
                break;
        }
    }

    private void ProcessarTexto(char c)
    {
        switch (c)
        {
            case '\x1B': _mode = Mode.Esc; break;
            case '\n':
                _text.Append('\n');
                _lineStart = _cursor = _text.Length;
                break;
            case '\r': _cursor = _lineStart; break;
            case '\b': _cursor = Math.Max(_lineStart, _cursor - 1); break;
            case '\a':
            case '\0':
                break;
            case '\t':
                int spaces = 8 - (_cursor - _lineStart) % 8;
                for (int i = 0; i < spaces; i++) InserirCaractere(' ');
                break;
            default:
                if (c >= ' ') InserirCaractere(c);
                break;
        }
    }

    private void InserirCaractere(char c)
    {
        if (_cursor < _text.Length) _text[_cursor] = c;
        else _text.Append(c);
        _cursor++;
    }

    private void AplicarComandoCsi(char final)
    {
        var parts = _args.ToString().TrimStart('?', '>', '=').Split(';');
        int p0 = int.TryParse(parts[0], out int parsed) ? parsed : 0;
        int n = p0 > 0 ? p0 : 1;

        switch (final)
        {
            case 'K':
                if (p0 == 0)
                {
                    _text.Length = Math.Min(_text.Length, _cursor);
                }
                else if (p0 == 1)
                {
                    for (int i = _lineStart; i < _cursor && i < _text.Length; i++) _text[i] = ' ';
                }
                else
                {
                    _text.Length = _lineStart;
                    _cursor = _lineStart;
                }
                break;

            case 'D': _cursor = Math.Max(_lineStart, _cursor - n); break;
            case 'C': _cursor = Math.Min(_text.Length, _cursor + n); break;
            case 'G': _cursor = Math.Clamp(_lineStart + n - 1, _lineStart, _text.Length); break;

            case 'P':
                int length = Math.Min(n, _text.Length - _cursor);
                if (length > 0) _text.Remove(_cursor, length);
                break;

            case 'J':
                if (p0 >= 2)
                {
                    _text.Clear();
                    _lineStart = _cursor = 0;
                }
                break;

        }
    }

    private void ReduzirBuffer()
    {
        if (_text.Length <= MaxChars) return;

        _text.Remove(0, TrimChars);
        _lineStart = Math.Max(0, _lineStart - TrimChars);
        _cursor = Math.Max(0, _cursor - TrimChars);
    }
}
