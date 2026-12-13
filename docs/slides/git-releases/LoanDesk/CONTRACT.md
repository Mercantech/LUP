# LoanDesk public HTTP API

## GET /loans/{activeLoans}

`activeLoans` is the number of items on loan **before** the next loan.
For a non-negative integer, the response is HTTP 200 with a JSON boolean
named `canBorrow`. It is true only when the student has fewer than three loans.

| Request | Expected response |
| --- | --- |
| `GET /loans/2` | `{"canBorrow":true}` |
| `GET /loans/3` | `{"canBorrow":false}` |

The files `loans-2.json` and `loans-3.json` capture actual response bodies.
Run `dotnet run --file Check.cs` to check the contract without starting a server.
