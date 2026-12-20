---
name: aspnet-core-trigger
runs: 1
max_turns: 6
allowed_tools: [Read, Glob, Grep, Skill]
plugins: ["../.."]
---

I want to add a new authorization policy to the API so only managers can delete customers.
