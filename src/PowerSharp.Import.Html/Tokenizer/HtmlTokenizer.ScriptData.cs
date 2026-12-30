// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;

namespace PowerSharp.Import.Html;

/// <content>The script data states of WHATWG HTML 13.2.5.4 and 13.2.5.15 to 13.2.5.31: a script can hold a comment, and in it a whole script element that does not end the script.</content>
internal ref partial struct HtmlTokenizer
{
    private static readonly SearchValues<char> s_scriptCommentStops = SearchValues.Create("-<\0\r");

    private void ScriptDataStep()
    {
        switch (State)
        {
            case HtmlTokenizerState.ScriptData:
                ScriptDataState();
                break;
            case HtmlTokenizerState.ScriptDataLessThanSign:
                ScriptDataLessThanSignState();
                break;
            case HtmlTokenizerState.ScriptDataEndTagOpen:
                TextEndTagOpenState(HtmlTokenizerState.ScriptData, HtmlTokenizerState.ScriptDataEndTagName);
                break;
            case HtmlTokenizerState.ScriptDataEndTagName:
                TextEndTagNameState(HtmlTokenizerState.ScriptData);
                break;
            case HtmlTokenizerState.ScriptDataEscapeStart:
                EscapeStartState(HtmlTokenizerState.ScriptDataEscapeStartDash);
                break;
            case HtmlTokenizerState.ScriptDataEscapeStartDash:
                EscapeStartState(HtmlTokenizerState.ScriptDataEscapedDashDash);
                break;
            case HtmlTokenizerState.ScriptDataEscaped:
                ScriptCommentState(HtmlTokenizerState.ScriptDataEscaped, HtmlTokenizerState.ScriptDataEscapedDash, endsAtGreaterThanSign: false);
                break;
            case HtmlTokenizerState.ScriptDataEscapedDash:
                ScriptCommentState(HtmlTokenizerState.ScriptDataEscaped, HtmlTokenizerState.ScriptDataEscapedDashDash, endsAtGreaterThanSign: false);
                break;
            case HtmlTokenizerState.ScriptDataEscapedDashDash:
                ScriptCommentState(HtmlTokenizerState.ScriptDataEscaped, HtmlTokenizerState.ScriptDataEscapedDashDash, endsAtGreaterThanSign: true);
                break;
            case HtmlTokenizerState.ScriptDataEscapedLessThanSign:
                EscapedLessThanSignState();
                break;
            case HtmlTokenizerState.ScriptDataEscapedEndTagOpen:
                TextEndTagOpenState(HtmlTokenizerState.ScriptDataEscaped, HtmlTokenizerState.ScriptDataEscapedEndTagName);
                break;
            case HtmlTokenizerState.ScriptDataEscapedEndTagName:
                TextEndTagNameState(HtmlTokenizerState.ScriptDataEscaped);
                break;
            case HtmlTokenizerState.ScriptDataDoubleEscapeStart:
                ScriptNameState(HtmlTokenizerState.ScriptDataEscaped, HtmlTokenizerState.ScriptDataDoubleEscaped);
                break;
            case HtmlTokenizerState.ScriptDataDoubleEscaped:
                ScriptCommentState(HtmlTokenizerState.ScriptDataDoubleEscaped, HtmlTokenizerState.ScriptDataDoubleEscapedDash, endsAtGreaterThanSign: false);
                break;
            case HtmlTokenizerState.ScriptDataDoubleEscapedDash:
                ScriptCommentState(HtmlTokenizerState.ScriptDataDoubleEscaped, HtmlTokenizerState.ScriptDataDoubleEscapedDashDash, endsAtGreaterThanSign: false);
                break;
            case HtmlTokenizerState.ScriptDataDoubleEscapedDashDash:
                ScriptCommentState(HtmlTokenizerState.ScriptDataDoubleEscaped, HtmlTokenizerState.ScriptDataDoubleEscapedDashDash, endsAtGreaterThanSign: true);
                break;
            case HtmlTokenizerState.ScriptDataDoubleEscapedLessThanSign:
                DoubleEscapedLessThanSignState();
                break;
            default:
                ScriptNameState(HtmlTokenizerState.ScriptDataDoubleEscaped, HtmlTokenizerState.ScriptDataEscaped);
                break;
        }
    }

    // 13.2.5.4
    private void ScriptDataState()
    {
        if (TryCopyRun(s_rawtextStops, _text))
        {
            return;
        }

        int c = Consume();
        switch (c)
        {
            case '<':
                State = HtmlTokenizerState.ScriptDataLessThanSign;
                break;
            case '\0':
                Error(HtmlParseError.UnexpectedNullCharacter);
                EmitCharacter(ReplacementCharacter);
                break;
            case Eof:
                EmitEndOfFile();
                break;
            default:
                EmitCharacter((char)c);
                break;
        }
    }

    // 13.2.5.15
    private void ScriptDataLessThanSignState()
    {
        switch (Consume())
        {
            case '/':
                _temp.Clear();
                State = HtmlTokenizerState.ScriptDataEndTagOpen;
                break;
            case '!':
                State = HtmlTokenizerState.ScriptDataEscapeStart;
                EmitCharacters("<!");
                break;
            default:
                EmitCharacter('<');
                Reconsume(HtmlTokenizerState.ScriptData);
                break;
        }
    }

    // 13.2.5.18 and 13.2.5.19
    private void EscapeStartState(HtmlTokenizerState next)
    {
        if (Consume() == '-')
        {
            State = next;
            EmitCharacter('-');
            return;
        }

        Reconsume(HtmlTokenizerState.ScriptData);
    }

    // 13.2.5.20 to 13.2.5.22, and 13.2.5.27 to 13.2.5.29 for a script in the comment, whose less-than sign is text at once
    private void ScriptCommentState(HtmlTokenizerState comment, HtmlTokenizerState afterDash, bool endsAtGreaterThanSign)
    {
        if (State == comment && TryCopyRun(s_scriptCommentStops, _text))
        {
            return;
        }

        int c = Consume();
        switch (c)
        {
            case '-':
                State = afterDash;
                EmitCharacter('-');
                break;
            case '<' when comment == HtmlTokenizerState.ScriptDataEscaped:
                State = HtmlTokenizerState.ScriptDataEscapedLessThanSign;
                break;
            case '<':
                State = HtmlTokenizerState.ScriptDataDoubleEscapedLessThanSign;
                EmitCharacter('<');
                break;
            case '>' when endsAtGreaterThanSign:
                State = HtmlTokenizerState.ScriptData;
                EmitCharacter('>');
                break;
            case '\0':
                Error(HtmlParseError.UnexpectedNullCharacter);
                State = comment;
                EmitCharacter(ReplacementCharacter);
                break;
            case Eof:
                Error(HtmlParseError.EofInScriptHtmlCommentLikeText);
                EmitEndOfFile();
                break;
            default:
                State = comment;
                EmitCharacter((char)c);
                break;
        }
    }

    // 13.2.5.23
    private void EscapedLessThanSignState()
    {
        int c = Consume();
        _temp.Clear();
        if (c == '/')
        {
            State = HtmlTokenizerState.ScriptDataEscapedEndTagOpen;
            return;
        }

        EmitCharacter('<');
        Reconsume(IsAsciiAlpha(c) ? HtmlTokenizerState.ScriptDataDoubleEscapeStart : HtmlTokenizerState.ScriptDataEscaped);
    }

    // 13.2.5.30
    private void DoubleEscapedLessThanSignState()
    {
        if (Consume() == '/')
        {
            _temp.Clear();
            State = HtmlTokenizerState.ScriptDataDoubleEscapeEnd;
            EmitCharacter('/');
            return;
        }

        Reconsume(HtmlTokenizerState.ScriptDataDoubleEscaped);
    }

    // 13.2.5.26 and 13.2.5.31: the name "script" opens or closes the script in the comment, and any other name changes nothing
    private void ScriptNameState(HtmlTokenizerState current, HtmlTokenizerState other)
    {
        int c = Consume();
        if (IsWhitespace(c) || c is '/' or '>')
        {
            State = _temp.AsSpan().SequenceEqual("script") ? other : current;
            EmitCharacter((char)c);
        }
        else if (IsAsciiAlpha(c))
        {
            _temp.Append(IsAsciiUpper(c) ? ToLower(c) : (char)c);
            EmitCharacter((char)c);
        }
        else
        {
            Reconsume(current);
        }
    }
}
