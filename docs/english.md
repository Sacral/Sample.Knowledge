# Sample.Knowledge · An MCP knowledge platform for a fictional print shop

A customer has paid and approved their artwork. Why is the order still waiting? The answer requires both a current policy and the state of the other jobs sharing a print run.

**3 minutes · Walk through a case.** Download and open the [offline page](index.html). Switch from INK-41 to INK-42 and preview the effect of approving the latest artwork. The run grows from eight eligible slots to eleven. The original data remains unchanged. The web page uses snapshots or HTTP queries and has no built-in AI assistant.

**15 minutes · Review the decisions.** The [design principles](knowledge-platform-design-principles.md) distinguish workflow instructions, current rules and history. The [architecture](architecture.md) separates retrieval from business calculations. [Evaluation](evaluation.md) compares lexical, dense and rank-fusion search on the same examples. The [paired evaluation](retrieval-experiment.md) separates document ranking, passage coverage and caution flags. It includes six questions that require two passages from the same source. Most documents are in Traditional Chinese.

**1–2 hours · Reproduce the experiment.** From the project root, start the lexical profile with `docker compose up -d --build --wait`. Open [the walkthrough](http://127.0.0.1:6254/) or connect your own AI client to `http://127.0.0.1:6254/mcp` using Streamable HTTP. See [Docker setup](docker-mcp.md) for BGE-M3, TEI and Qdrant. Compare the client’s evidence with [six cases](codex-verification.md).

All records are synthetic. The 17 MCP tools are read-only. This local demonstration has no production account or authorization system.
