import type { ImportError } from '../api/types';
import { csvField, ERROR_CSV_COLUMNS, toCsv } from './csv';

describe('csv', () => {
  it('quotes fields with delimiters, quotes and line breaks (RFC 4180)', () => {
    expect(csvField('plain')).toBe('plain');
    expect(csvField('a,b')).toBe('"a,b"');
    expect(csvField('say "hi"')).toBe('"say ""hi"""');
    expect(csvField('two\nlines')).toBe('"two\nlines"');
    expect(csvField(null)).toBe('');
    expect(csvField(42)).toBe('42');
  });

  it('neutralizes spreadsheet formulas but keeps negative numbers', () => {
    expect(csvField('=HYPERLINK("x")')).toBe('"\'=HYPERLINK(""x"")"');
    expect(csvField('@SUM(A1)')).toBe("'@SUM(A1)");
    expect(csvField('-12.5')).toBe('-12.5');
  });

  it('builds the error report with a header row and CRLF line endings', () => {
    const rows: ImportError[] = [
      {
        rowNumber: 7,
        loanNumber: 'ACB-0000007',
        field: 'PropertyZip',
        code: 'INVALID_ZIP',
        message: "'7820' is not a 5-digit ZIP, or ZIP+4",
        rawValue: '7820',
      },
      {
        rowNumber: 9,
        loanNumber: null,
        field: null,
        code: 'MISSING_FIELD',
        message: 'x',
        rawValue: null,
      },
    ];
    expect(toCsv(rows, ERROR_CSV_COLUMNS)).toBe(
      'Row,Loan number,Field,Code,Message,Raw value\r\n' +
        `7,ACB-0000007,PropertyZip,INVALID_ZIP,"'7820' is not a 5-digit ZIP, or ZIP+4",7820\r\n` +
        '9,,,MISSING_FIELD,x,\r\n',
    );
  });
});
