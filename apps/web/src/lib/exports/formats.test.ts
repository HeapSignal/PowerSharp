import { describe, expect, it } from 'vitest';
import { formatName, targetOf } from './formats';

const format = (name: string, extension: string, multiFile = false) => ({ format: name, mediaType: 'x/y', extension, available: true, multiFile });

describe('formats', () => {
  it('have a name and a file name', () => {
    expect([formatName(format('pdf', '.pdf')), targetOf('Q3: plan', format('pdf', '.pdf'))]).toEqual(['PDF document (.pdf)', 'Q3 plan.pdf']);
    expect([formatName(format('png', 'png', true)), targetOf('Q3', format('png', 'png', true))]).toEqual(['PNG pictures (.zip)', 'Q3 png.zip']);
    // Two web pages of one deck are two names in the list of files.
    expect([targetOf('Q3', format('html', '.html')), targetOf('Q3', format('html5', '.html'))]).toEqual(['Q3.html', 'Q3 html5.html']);
    expect(formatName(format('new', 'new'))).toBe('new (.new)');
  });
});
