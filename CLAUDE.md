# Project rules

## Document design decisions as you build

Every feature, enemy, affix or system change leaves its reasoning in the repo, not only in the chat.

- Design docs live in `Docs/Design/<TOPIC>.md`. If a new system has no doc yet, create one. Each doc keeps a short status line at the top and an **Implementation log** section at the bottom.
- Before the final summary of a piece of work, update the doc and commit it together with the code:
  - **Status:** one or two lines. Do not append to a growing paragraph.
  - **Where the code is:** files, roles/ids, settings headers.
  - **Decisions and deviations:** a table row for every non-obvious choice, every place the build differs from the plan, and why.
  - **Known gaps:** what was not verified, what is untested or unbalanced, limitations of the approach. Say so plainly.
  - **Process notes:** anything the next person must do (scene rebuild, asset step, files deliberately left out of the commit, test setup).
- If something said earlier in the conversation turns out to be wrong, correct it in the doc and tell the user.
- Update the matching memory note (`MEMORY.md` index) so future sessions find the doc.
- Keep the plan sections of a doc honest: when the build overrules the plan, mark it in the log instead of leaving both versions unexplained.
