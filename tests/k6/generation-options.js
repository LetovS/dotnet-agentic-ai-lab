import http from 'k6/http';
import { check } from 'k6';
import exec from 'k6/execution';

const BASE_URL = (__ENV.BASE_URL || 'https://localhost:5005')
    .replace(/\/+$/, '');

const MODEL = __ENV.MODEL || 'qwen2.5:3b';
const EXPERIMENT = __ENV.EXPERIMENT || 'Temperature';
const GIT_COMMIT = __ENV.GIT_COMMIT || 'unknown';

const BASELINE = {
    temperature: 0.8,
    topP: 0.9,
    topK: 40,
    maxOutputTokens: 128,
    seed: 42
};

const CREATIVE_PROMPT = `
Suggest exactly five original names for a .NET AI assistant
for an enterprise document management system.

Format each line as:
Name - explanation of no more than five words.

No introduction or conclusion.
Answer in English.
`.trim();

const TECHNICAL_PROMPT = `
Explain Retrieval-Augmented Generation in detail.
Describe its architecture, components, indexing,
retrieval, generation, limitations and practical
application in an enterprise document management system.
`.trim();

const EXPERIMENTS = {
    Temperature: {
        parameter: 'temperature',
        values: [0.0, 0.3, 0.8, 1.5],
        seeds: [42, 123],
        prompt: CREATIVE_PROMPT
    },

    TopK: {
        parameter: 'topK',
        values: [1, 10, 40, 100],
        seeds: [42, 123],
        prompt: CREATIVE_PROMPT
    },

    TopP: {
        parameter: 'topP',
        values: [0.2, 0.5, 0.9, 1.0],
        seeds: [42, 123],
        prompt: CREATIVE_PROMPT
    },

    Seed: {
        parameter: 'seed',
        values: [42, 42, 123],
        seeds: [42],
        prompt: CREATIVE_PROMPT
    },

    MaxOutputTokens: {
        parameter: 'maxOutputTokens',
        values: [32, 128, 512],
        seeds: [42],
        prompt: TECHNICAL_PROMPT
    }
};

const experiment = EXPERIMENTS[EXPERIMENT];

if (!experiment) {
    throw new Error(`Unknown experiment: ${EXPERIMENT}`);
}

const CASES = [];

for (const seed of experiment.seeds) {
    for (const value of experiment.values) {
        CASES.push({
            value,
            options: {
                ...BASELINE,
                seed,
                [experiment.parameter]: value
            }
        });
    }
}

export const options = {
    setupTimeout: '6m',

    scenarios: {
        generation: {
            executor: 'shared-iterations',
            vus: 1,
            iterations: CASES.length,
            maxDuration: '45m'
        }
    },

    thresholds: {
        'checks{phase:experiment}': ['rate==1'],
        'http_req_failed{phase:experiment}': ['rate==0'],
        iterations: [`count==${CASES.length}`]
    },

    summaryTrendStats: [
        'min',
        'med',
        'avg',
        'max',
        'p(90)',
        'p(95)'
    ]
};

function requestChat(message, generationOptions, tags) {
    return http.post(
        `${BASE_URL}/api/chat`,
        JSON.stringify({
            message,
            options: generationOptions
        }),
        {
            headers: {
                'Content-Type': 'application/json'
            },
            timeout: '5m',
            tags
        }
    );
}

function readResponse(response) {
    try {
        return response.json('response');
    } catch {
        return null;
    }
}

export function setup() {
    const response = requestChat(
        experiment.prompt,
        BASELINE,
        {
            phase: 'warmup',
            model: MODEL
        }
    );

    if (response.status !== 200 ||
        typeof readResponse(response) !== 'string') {
        throw new Error(
            `Warmup failed: ` +
            `url=${BASE_URL}/api/chat; ` +
            `status=${response.status}; ` +
            `errorCode=${response.error_code}; ` +
            `error=${response.error}; ` +
            `body=${response.body}`
        );
    }

    console.log(JSON.stringify({
        type: 'metadata',
        executedAt: new Date().toISOString(),
        gitCommit: GIT_COMMIT,
        model: MODEL,
        experiment: EXPERIMENT,
        prompt: experiment.prompt,
        baseline: BASELINE,
        expectedRuns: CASES.length
    }));
}

export default function () {
    const index = exec.scenario.iterationInTest;
    const testCase = CASES[index];

    const tags = {
        phase: 'experiment',
        model: MODEL,
        experiment: EXPERIMENT,
        parameter: experiment.parameter,
        value: String(testCase.value),
        seed: String(testCase.options.seed)
    };

    const response = requestChat(
        experiment.prompt,
        testCase.options,
        tags
    );

    const text = readResponse(response);

    check(response, {
        'HTTP status is 200': r => r.status === 200,
        'Response contains text property':
            () => typeof text === 'string'
    }, tags);

    console.log(JSON.stringify({
        type: 'result',
        run: index + 1,
        model: MODEL,
        experiment: EXPERIMENT,
        parameter: experiment.parameter,
        value: testCase.value,
        options: testCase.options,
        statusCode: response.status,
        durationMs: response.timings.duration,
        waitingMs: response.timings.waiting,
        responseChars:
            typeof text === 'string' ? text.length : null,
        response: text,
        error: response.status !== 200
            ? response.body
            : null
    }));
}
