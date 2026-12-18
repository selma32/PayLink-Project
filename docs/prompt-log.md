# Prompt.log

## 1
Date: 24-Nov-2026\
Author: Salma Kandil\
Stage: requirements\
Tool and model: claude projects (Sonnet 5.5 Medium)\
Prompt: turn FR-1 into a user story written with the format given/when/then\
Summary of answer: a user story for FR-1 with 4 different Scenarios (Successful - Already registered - Invalid - Audit trail)\
Verdict & why: Fixed (Audit log is added to the end of the successful scenario)


## 2
Date: 24-Nov-2026\
Author: Salma Kandil\
Stage: requirements\
Tool and model: claude projects (Sonnet 5.5 Medium)\
Prompt: turn FR-2 into a user story written with the format given/when/then\
Summary of answer: a user story for FR-2 with 2 different Scenarios (Upgrade succeeds - Not upgraded)\
Verdict & why: Rejected (it gave the user story from the perspective of the admin:
"As an admin, I want to upgrade a customer to VERIFIED ..."
I found "As a basic customer, I want to be upgraded to VERIFIED ..." to make the most sense as getting an upgrade is a user choice
also adding another scenario: already VERIFIED)


## 3
Date: 24-Nov-2026\
Author: Salma Fathy\
Stage: requirements\
Tool and model: ChatGPT-GPT-6\
Prompt: Create user stories for FR-13. Constraints: Follow the timeout rules in the brief.\
Summary of answer: cover re-query attempts and unresolved payments, and avoid inventing retry behavior.	Generated scenarios with retry intervals and automatic refunds\
Verdict & why: Rejected: The output assumed that if a payment is unresolved it should be refunded automatically, while in this case the conflict should be resolved through reconiliation


## 4
Date: 24-Nov-2026\
Author: Salma Fathy\
Stage: requirements\
Tool and model: ChatGPT-GPT-6\
Prompt: Create user stories for FR-14.\
Summary of answer: generated callback scenarios but did not cover a failed callback arriving after a completed payment \
Verdict & why: fixed: added a conflicting callback scenario to ensure completed payment remains unchanged and the conflict is logged.


## 5
Date: 26-Nov-2026\
Author: Sohila Maher\
Stage: Requirements\
Tool and model: Claud.ai\
Prompt: Act as a Senior Business Analyst.\
Analyze this FR-15 to FR-21
User Story must follow this format:As a [user role],
I want to [action], So that [business value].
Provide acceptance criteria for the User Stories using Given, When, Then format. Do not remove any mandatories.
Summary of answer: given 7 user stories\
Verdict & why: Fixed "some of scenarioes where missing parts like billers to check if they are avalable not just active to prevent servers from breaking down, also detailing the process like instead of saying{it uses AquaCo's XML


## 6
Date: 24-Nov-2026\
Author: Shrouk Esam\
Stage: requirements\
Tool and model: claude.ai \
Prompt: Write a user story for FR-22 (customer receives an SMS and a push message on completion and on failure) as given/when/then, using only the payment states from the brief\
Summary of answer: a user story for FR-22 with 3 criteria (Completed notification, Failed notification, notification accuracy)\
Verdict & why: Fixed ("in progress" is not a valid state, so it became SentToBiller; the "accuracy" criterion was untestable, so it was removed; added Unknown → Failed and the SMS-provider-down case, so the final story has 4 criteria)


## 7
Date: 24-Nov-2026\
Author: Shrouk Esam\
Stage: requirements\
Tool and model: claude.ai \
Prompt: (your prompt) Write a user story for FR-27 (a customer can request a refund of a completed payment, support approves it) as given/when/then\
Summary of answer: a user story for FR-27 with 4 scenarios (request refund, support approves, not Completed, another customer's payment)\
Verdict & why: Fixed (ignored that Completed is a final state and only Failed can become Refunded, so we decided the payment stays Completed and the refund is a separate record; approval did not return money, so a ledger entry and audit record were added; added the reject and duplicate-request scenarios)\


## 8
Date: 7-Dec-2026\
Author: Salma Kandil\
Stage: Implementation\
Tool and model: claude projects (Sonnet 5.5 Medium)\ 
Prompt: how to fix the C# Doctor net10.0 warning)\
Summary of answer: suggested the .NET SDK version was causing the System.Security.Cryptography.Pkcs line to be added\
Verdict & why: Fixed. The SDK was not the cause. The warning comes from a transitive package with known vulnerabilities, kept the change out of the commit and reported it to the team.


## 9
Date: 18-Dec-2026\
Author: Sohila Maher\
Stage: Implementation\
Tool and model: claude.ai (Claude Sonnet 5.5)\
Prompt: "okay lets do all of this one by one, u need to tell me the code, where to put it, the commands needed" (step 1: make the fee calculator use the Strategy pattern, test first)\
Summary of answer: an IFeeStrategy interface with Fixed, Percentage and Tiered strategies; tests first (red), then the strategies (green), then FeeCalculator choosing a strategy (cleanup)\
Verdict & why: Accepted. The 28 existing and new tests stayed green after the refactor. Known limit, written in the pattern note: FeeCalculator still picks the strategy with a switch, so a new service type still needs an edit there.


## 10
Date: 18-Dec-2026\
Author: Sohila Maher\
Stage: Implementation\
Tool and model: claude.ai (Claude Sonnet 5.5)\
Prompt: step 2 of the same plan: credit the agent commission when a payment completes, test first\
Summary of answer: a CommissionService with 8 integration tests, and commands to commit red, green and cleanup one after the other\
Verdict & why: Fixed. The test file was saved in src/PayLink.Api instead of tests/PayLink.Tests, so the build failed with 27 errors, and the red and green commits were made without a real test run. The answer did not stop the commands when the build failed. We reset the branch, moved the file and redid red, green and cleanup so the history shows a real failing test first.


## 11
Date: 18-Dec-2026\
Author: Sohila Maher\
Stage: Implementation\
Tool and model: claude.ai (Claude Sonnet 5.5)\
Prompt: check that main builds after the pull (the reconciliation files showed red lines)\
Summary of answer: PowerShell commands that used grep and git stash show stash@{0}\
Verdict & why: Fixed. grep does not exist in PowerShell and stash@{0} must be quoted, so the commands failed. Replaced with Select-String and "stash@{0}".


## 12
Date: 18-Dec-2026\
Author: Sohila Maher\
Stage: Implementation\
Tool and model: claude.ai (Claude Sonnet 5.5)\
Prompt: step 3: admin endpoint to edit fees and limits with an audit record, test first\
Summary of answer: a SettingsService, 14 integration tests and an endpoint file; it said the red run should fail with NotImplementedException\
Verdict & why: Fixed. The integration tests need Docker, which was not running, so all 14 failed with "Docker is either not running" and not with the expected error. That would have been a red for the wrong reason, so I started Docker Desktop and ran the red again before committing.


## 13
Date: 18-Dec-2026\
Author: Sohila Maher\
Stage: Implementation\
Tool and model: claude.ai (Claude Sonnet 5.5)\
Prompt: step 4: pipeline with coverage, deploy on main, health check and rollback\
Summary of answer: a ci.yml whose deploy step started every service in docker-compose.yml\
Verdict & why: Fixed. docker compose up --build failed locally because the compose file has a mock-aquaco service with an empty Dockerfile. Changed the deploy to start only the api and its database, which is also right because mocks are not part of the real system.


## 14
Date: 18-Dec-2026\
Author: Sohila Maher\
Stage: Implementation\
Tool and model: claude.ai (Claude Sonnet 5.5)\
Prompt: merge origin/main into my branch before opening the pull request\
Summary of answer: the command git merge origin/main, with no warning about the editor\
Verdict & why: Fixed. Git opened vim for the merge message and the next commands were pasted into it, so the merge commit message contained those commands. Set core.editor to notepad, finished the merge with --no-edit and amended the message before pushing.



## 15
Date: 18-Dec-2026\
Author: Sohila maher\
Stage: Implementation\
Tool and model: claude.ai (Claude Sonnet 5.5)\
Prompt: Person A task 12: refund request of a completed payment and its approval by support, a separate record with ledger entries, the payment stays Completed. Use the same style as the verification feature.\
Summary of answer: RefundService (request, approve, reject, list pending), RefundEndpoints and 10 integration tests. Approve writes one ledger transaction of three Refund entries that add up to zero (customer, biller, fee income), locks the wallet, and writes an audit record.\
Verdict & why: Accepted after testing. I read the code against US-27 (scenarios 1 to 6, Q33 and Q34) and all 335 tests passed. I checked that the full amount including the fee goes back and that two approvals at the same moment refund only once.


## 16
Date: 18-Dec-2026\
Author: Sohila maher\
Stage: Implementation\
Tool and model: claude.ai (Claude Sonnet 5.5)\
Prompt: how do I prove that adding the dummy biller changed only the integration module (hard case 8)\
Summary of answer: use git log --stat on the adapter file as the evidence that only one file changed.\
Verdict & why: Fixed. With a file path, git log --stat only lists the files that match that path, so it hid the test file in the same commit. I ran git show --stat on the commit instead and it showed two files (the adapter and its test), and the report note lists both.

## 17
Date: 07-Dec-2026\
Author: Shrouk Esam\
Stage: implementation (database)\
Tool and model: claude.ai (Claude Sonnet 5.5)\
Prompt: I installed PostgreSQL and I know nothing about EF Core. From our ER diagram, what do I do step by step to create the database?\
Summary of answer: a step list: install the EF Core tools and packages, add a connection string, create an empty AppDbContext, then entities and a migration. The commands installed the newest packages without a version.\
Verdict & why: Fixed (the newest Microsoft.EntityFrameworkCore.Design is 11.0.0 and targets .NET 11, but our project is net10.0, so the build failed with NU1202. I pinned --version 10.0.0 for both EF Core packages and for the dotnet-ef tool. Rule for the team: pin EF Core package versions to the project's .NET version)

## 18
Date: 07-Dec-2026\
Author: Shrouk Esam\
Stage: implementation (project structure)\
Tool and model: claude.ai (Claude Sonnet 5.5)\
Prompt: I want to create the module folders and push them so the team can start.\
Summary of answer: commands that created nine folders under src/PayLink.Api, including a folder called Wallet.\
Verdict & why: Fixed (a folder called Wallet invites the namespace PayLink.Api.Wallet, which clashes with the class Wallet. The AI noticed this one step later. I renamed the folder to Accounts in a small pull request before any code was inside it)

## 19
Date: 09-Dec-2026\
Author: Shrouk Esam\
Stage: implementation (database)\
Tool and model: claude.ai (Claude Sonnet 5.5)\
Prompt: I uploaded my AddPayments migration and asked what to do.\
Summary of answer: the AI first guessed that the earlier migration AddFeeConfiguration was empty, and that this is why AddPayments also created FeeRules, FeeTiers and SystemSettings.\
Verdict & why: Fixed (the guess was wrong: when I pasted the real AddFeeConfiguration file, it already created those three tables, so applying both migrations would fail with "relation already exists". I removed the three CreateTable blocks, their four indexes and the matching DropTable lines from AddPayments, then checked it with Select-String, dotnet ef migrations has-pending-model-changes and the table list in psql)