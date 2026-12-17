# docs: instructions for agents

Plans (`plans/`), specs (`specs/`), decisions (`decisions/`), research from the emulator (`research/`), reviews (`reviews/`) and the user guide (`guide/`).

- A plan or spec is held to the same rules as code. More than about five phases, or a task list longer than the problem statement, means it has grown its own requirements (principle 2.18).
- A decision is never deleted or rewritten. When it changes, add a section to the area's file in `decisions/` and mark the old one **Superseded**, with a link to the new one.
- The guide is for an operator, not a programmer: what to click, type or copy, in order, one action per step, with the result after each. No code names or file paths unless the reader must type or open them. Each settings key appears once, in the table on `guide/02-configure.md`. A problem reads "You see", then what it means, then what to do.
- Every guide page starts with a `Derived from` comment listing the files, and the parts of them, its statements come from. Write nothing from memory of how the bot probably works, and keep the list true when the page changes.
- Every guide page ends with a `Next:` link; a new page gets its line in `guide/README.md`.
