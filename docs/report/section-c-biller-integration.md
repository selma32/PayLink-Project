## Hard case 8: adding a new biller

A dummy biller (`DUMMYBILL`) was added to test modifiability (NFR-4).

**Files changed (commit 5134515, merged to main):**
- `src/PayLink.Api/Integrations/DummyBillerAdapter.cs` (new)
- `tests/PayLink.Tests/Integrations/DummyBillerAdapterTests.cs` (new)

**Files not changed:** `Program.cs`, `Payments/*`, `Billers/*`, `Fraud/*`, database migrations.

**Why:** `BillerAdapterRegistration.AddBillerAdapters()` scans the assembly for every
`IBillerAdapter` and registers it, and `BillerAdapterFactory` selects the adapter whose
`BillerCode` equals the biller's code. The biller row was created at runtime through the
admin catalog endpoint (`POST /api/admin/billers/`) and a service was added to it, so no
migration or code change was needed. `GET /api/billers` then listed `DUMMYBILL` with its
service and the `account_number` input field.

**Result:** the full test suite passes (309 tests, 0 failed), including the 4 tests for
the dummy adapter.