# Mental models: from tokens to agents

[Русская версия](mental-models.ru.md) · [Research report](README.md)

The purpose of these analogies is to recover the mechanism from memory, not replace the underlying technical definitions. An application engineer needs a reliable operational model before diving into training mathematics.

## The inference loop

```mermaid
flowchart TD
  A[Prompt and messages] --> B[Chat template and tokenization]
  B --> C[Transformer: context and fixed weights]
  C --> D[Next-token logits]
  D --> E[Sampler: TopK, TopP, Temperature, Seed]
  E --> F[Choose next token]
  F --> G[Append token; update inference state]
  G --> H{End token, stop or budget?}
  H -- No --> C
  H -- Yes --> I[Detokenize and return output]
```

This is a conceptual diagram, not a promise about the order of the runtime's sampler filters. Prefill processes the input and builds attention-related state; decode continues one token at a time, reusing cached key/value representations when supported. A token can be a word, part of a word or punctuation. Model weights and vocabulary remain fixed during inference, while context, activations and next-token scores change. The sampler does not train the model.

## The traveler mnemonic

| Concept | Mnemonic | Boundary of the analogy |
|---|---|---|
| Weights | Experience accumulated before the journey | Learned numeric parameters, not a verified fact database |
| Prompt | Destination and instructions | Does not guarantee the route or result |
| TopK | Maximum number of roads admitted | Keeps the highest-ranked K token candidates at each step |
| TopP | Keep the best roads until their total support reaches a threshold | The number of retained candidates depends on the distribution and other filters |
| Temperature | Willingness to take a less likely road / democracy coefficient | Rescales logits; zero is usually greedy; does not add knowledge |
| Seed | Initial state of the lottery | Reproducible pseudorandom choices under matching conditions, not subjective opinion or an exclusion list |
| ContextLength | Backpack capacity | Token budget of the active context, not persistent memory; truncation/overflow handling is provider-dependent |
| MaxOutputTokens | Fuel / room for maneuvers | Cap on generated tokens, not guaranteed reasoning depth or a fixed response length |
| KV Cache | Notebook of earlier calculations | Cached attention keys/values, not stored answers or long-term memory |

Example: roads have hypothetical support 60%, 25%, 10%, 5%. TopK=2 retains two roads. TopP=0.8 also retains the first two (85% cumulative mass) in this example. TopP=0.9 needs three (95%). This example assumes a single filter on the displayed distribution. With multiple filters their order and renormalization matter. Temperature changes the distribution; the seed initializes the random generator used to sample from it. Greedy choice follows the highest score, which need not be factually correct.

## Do alternatives disappear?

A binary search finds an existing answer in a suitably ordered space; an autoregressive LLM **builds** an answer. It selects a single next token and recomputes scores for the next step. It does not ordinarily traverse and prune a fixed, precomputed tree of all possible answers.

```text
A country of ...
  +-- opportunity       <- selected (illustrative words, not exact tokenization)
  +-- culture           <- not selected at this position
  +-- contrasts

A country of opportunity ...
  +-- and              <- selected
  +-- for

A country of opportunity and ...
  +-- culture           <- possible again at a different position
  +-- tradition
```

A discarded token at one position is not banned from later positions. Similar meanings may reappear through different continuations; the number of eligible alternatives need not shrink. There are no explicit neural roads labeled with these concepts. The already emitted prefix is not erased by ordinary decoding. A later token can express a correction, but not undo that prefix. An external system can discard or replace a draft and regenerate from an earlier context state.

Extra output budget allows a model to continue its answer and possibly express a correction or explore an alternative in text; it does not cause automatic backtracking. The MaxOutputTokens experiment showed a longer continuation of the same prefix, not improved reasoning. Thinking models may allocate generated tokens differently; that is a later experiment.

## From sampling to agentic workflows

| Approach | Analogy |
|---|---|
| Greedy decoding | Take the road with the highest score |
| Sampling | Choose a road probabilistically |
| Beam search | Maintain several candidate routes |
| Tree of Thoughts | Chess player considers moves, develops and evaluates alternative lines |
| RAG | Bring a map and reference material into context |
| Tool calling | Use an external instrument rather than guess |
| Agentic workflow | Generate, verify, replan and stop under explicit rules |

Tree of Thoughts is a search strategy over candidate reasoning states, not a claim about a standard LLM's built-in decoding. See [Yao et al. (2023)](https://arxiv.org/abs/2305.10601). In a chat, a correction adds new evidence; the old error remains if history still contains it. A workflow can manage that history explicitly.

```mermaid
flowchart TD
  A[Task and trusted context] --> B[LLM proposes a draft]
  B --> C[Validator: schema, domain rules, tools or tests]
  C --> D{Acceptable?}
  D -- Yes --> E[Final result]
  D -- No, budget remains --> F[Correct context / revise or regenerate]
  F --> B
  D -- No, budget exhausted --> G[Escalate or return explicit failure]
```

A probabilistic generator can operate inside a deterministic control system. JSON Schema, business rules, database checks and unit tests can validate specific properties. Neither an LLM critic nor deterministic checks guarantee all aspects of truth. Budget, permissions and termination must be controlled by the application.

## Optional learning path

Tokenization → embeddings → Transformer/attention → logits/softmax → sampling → prefill/decode → KV Cache → quantization → pre-training/fine-tuning/post-training. Goal: understand inference, constraints, quality and resources at an AI-engineering level. The mathematics of learning and model adaptation belongs to the optional ML track.
