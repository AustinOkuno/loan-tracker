import { parseLoanQuery, toSearchParams } from './loanQuery';

describe('loan query <-> URL', () => {
  it('parses valid params and drops values the API would reject', () => {
    const query = parseLoanQuery(
      new URLSearchParams(
        'status=Lapsed&status=Bogus&status=Missing&lpiStage=Nope&lender=ACB&sort=-principalBalance&page=0&pageSize=999',
      ),
    );
    expect(query).toEqual({
      status: ['Lapsed', 'Missing'],
      lender: 'ACB',
      sort: '-principalBalance',
      page: 1,
      pageSize: 200,
    });
  });

  it('round-trips and omits defaults from the URL', () => {
    const params = toSearchParams({
      status: ['ExpiringSoon'],
      lpiStage: 'ForcePlace',
      search: 'garza',
      page: 1,
      pageSize: 25,
    });
    expect(params.toString()).toBe('status=ExpiringSoon&lpiStage=ForcePlace&search=garza');
    expect(parseLoanQuery(params)).toMatchObject({ status: ['ExpiringSoon'], search: 'garza' });
  });
});
