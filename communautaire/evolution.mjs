import { createHash } from 'node:crypto';

const day = 86_400_000;
const patchPattern = /^[0-9]{2,3}\.[0-9]{1,3}(?:\.[0-9]{1,3})?(?:\.[0-9]{3,8})?$/;
const sigmoid = score => 1 / (1 + Math.exp(-Math.max(-30, Math.min(30, score))));
const dot = (a, b) => a.reduce((total, x, i) => total + x * b[i], 0);
const digest = value => createHash('sha256').update(value).digest('hex');
const defaults = { fit: 250, calibration: 60, test: 80, monitor: 80 };
const minimumPeople = { fit: 20, calibration: 10, test: 10, monitor: 10 };

export function modelKey(patch, mode, round, target) {
    if (typeof patch !== 'string' || !patchPattern.test(patch) || !['solo', 'duo'].includes(mode) ||
        !Number.isInteger(round) || round < 1 || round > 20 || !['first', 'upper'].includes(target)) return null;
    return { patch, mode, round, target, place: target === 'first' ? 1 : mode === 'duo' ? 2 : 4 };
}

export function contributorPartition(member) {
    const bucket = parseInt(digest(member).slice(0, 8), 16) % 100;
    return bucket < 55 ? 'fit' : bucket < 70 ? 'calibration' : bucket < 85 ? 'test' : 'monitor';
}

function readExamples(rows, key, cutoff) {
    const seen = new Set(), perPerson = new Map(), examples = [];
    for (const row of rows) {
        if (row.patch !== key.patch || row.mode !== key.mode || typeof row.member !== 'string' || !row.member ||
            typeof row.id !== 'string' || !row.id || !Number.isSafeInteger(row.played) ||
            !Number.isSafeInteger(row.received) || row.received < cutoff ||
            !Number.isInteger(row.place) || row.place < 1 || row.place > (key.mode === 'duo' ? 4 : 8)) continue;
        const identity = row.member + ':' + row.id;
        if (seen.has(identity)) continue;
        seen.add(identity);
        if ((perPerson.get(row.member) ?? 0) >= 24) continue;

        let snapshots;
        try { snapshots = JSON.parse(row.snapshots); } catch { continue; }
        if (!Array.isArray(snapshots) || snapshots.length > 40) continue;
        const s = snapshots.find(snapshot => snapshot?.round === key.round);
        if (!s || !Array.isArray(s.board) || s.board.length > 7 || !Number.isInteger(s.tier) || s.tier < 1 || s.tier > 7 ||
            !Number.isInteger(s.life) || s.life < 0 || s.life > 1000 || !Number.isInteger(s.gold) || s.gold < 0 || s.gold > 100) continue;
        perPerson.set(row.member, (perPerson.get(row.member) ?? 0) + 1);
        examples.push({ member: row.member, group: contributorPartition(row.member), played: row.played, received: row.received,
            y: Number(row.place <= key.place),
            x: [1, (s.tier - 3) / 3, (s.board.length - 3) / 4, (Math.min(s.life, 50) - 25) / 25, (Math.min(s.gold, 15) - 5) / 10] });
    }
    return examples.sort((a, b) => a.played - b.played);
}

function population(examples) {
    const counts = new Map();
    for (const row of examples) counts.set(row.member, (counts.get(row.member) ?? 0) + 1);
    return { examples, people: counts.size, size: examples.length, weight: row => 1 / counts.get(row.member) / counts.size };
}

function enough(group, name, limits) {
    return group.people >= minimumPeople[name] && group.size >= limits[name] &&
        group.examples.some(x => x.y === 0) && group.examples.some(x => x.y === 1);
}

function expectation(group, measure) {
    return group.examples.reduce((sum, item) => sum + measure(item) * group.weight(item), 0);
}

function score(group, predict) {
    const loss = expectation(group, row => (predict(row) - row.y) ** 2);
    return Math.max(0, Math.min(1, loss));
}

export function estimate(model, x) {
    return sigmoid(dot(model.weights, x) / model.temperature);
}

function fitWeights(group) {
    const weights = [0, 0, 0, 0, 0];
    for (let epoch = 0; epoch < 220; epoch++) {
        const gradient = [0, 0, 0, 0, 0];
        for (const row of group.examples) {
            const error = (sigmoid(dot(weights, row.x)) - row.y) * group.weight(row);
            for (let i = 0; i < gradient.length; i++) gradient[i] += error * row.x[i];
        }
        for (let i = 0; i < weights.length; i++) weights[i] -= .35 * (gradient[i] + (i === 0 ? 0 : .012 * weights[i]));
    }
    return weights;
}

function temperature(group, weights) {
    const candidates = [1, .6, .75, .9, 1.15, 1.35, 1.65, 2, 2.5];
    let best = Infinity, chosen = 1;
    for (const option of candidates) {
        const error = expectation(group, row => {
            const p = sigmoid(dot(weights, row.x) / option);
            return -Math.log(Math.max(1e-12, row.y ? p : 1 - p));
        });
        if (error < best) { best = error; chosen = option; }
    }
    return chosen;
}

function evaluate(group, active, previous) {
    const loss = score(group, row => estimate(active, row.x));
    const recentPrior = expectation(group, row => row.y);
    const baseline = score(group, () => recentPrior);
    const delta = Math.max(...active.means.map((mean, i) =>
        Math.abs(mean - expectation(group, row => row.x[i + 1]))));
    const old = previous ? score(group, row => estimate(previous, row.x)) : null;
    return { size: group.size, contributors: group.people, loss, baseline, previous: old, drift: delta };
}

export function evolve(rows, key, registry = {}, options = {}) {
    const limit = { ...defaults, ...options.limits };
    const now = options.now ?? Date.now();
    const retention = options.retention ?? 60;
    const expiryBoundary = now - retention * day;
    let active = registry.active?.sourceSince >= expiryBoundary ? registry.active : null;
    let previous = registry.previous?.sourceSince >= expiryBoundary ? registry.previous : null;
    let testedThrough = registry.testedThrough ?? 0;
    let monitoredThrough = registry.monitoredThrough ?? 0;
    let observation = registry.observation ?? null;
    const result = status => ({ active, previous, testedThrough, monitoredThrough, observation, status });
    const examples = readExamples(rows, key, expiryBoundary);

    if (active) {
        const since = Math.max(monitoredThrough, active.validatedThrough);
        const monitoring = population(examples.filter(x => x.group === 'monitor' && x.played > since));
        if (enough(monitoring, 'monitor', limit)) {
            observation = evaluate(monitoring, active, previous);
            monitoredThrough = monitoring.examples.at(-1).played;
            if (observation.loss >= observation.baseline + .015 ||
                observation.loss > active.brier + .035 && observation.drift >= .35) {
                if (previous && observation.previous + .01 < Math.min(observation.loss, observation.baseline)) {
                    active = previous;
                    previous = null;
                    return result('rollback');
                }
                active = previous = null;
                return result('withdrawn');
            }
        }
    }

    const fitEnd = examples[Math.floor(examples.length * .50)]?.played;
    const calibrationEnd = examples[Math.floor(examples.length * .70)]?.played;
    const train = population(examples.filter(x => x.group === 'fit' && x.played < fitEnd));
    const calibration = population(examples.filter(x => x.group === 'calibration' && x.played >= fitEnd && x.played < calibrationEnd));
    const test = population(examples.filter(x => x.group === 'test' && x.played >= calibrationEnd && x.played > testedThrough));
    if (!enough(train, 'fit', limit) || !enough(calibration, 'calibration', limit) || !enough(test, 'test', limit))
        return result(active ? 'maintained' : 'insufficient');

    const weights = fitWeights(train);
    const scale = temperature(calibration, weights);
    const prior = expectation(train, row => row.y);
    const baseline = score(test, () => prior);
    const incumbent = active ? score(test, row => estimate(active, row.x)) : null;
    const candidate = score(test, row => estimate({ weights, temperature: scale }, row.x));
    testedThrough = test.examples.at(-1).played;
    if (candidate + .005 >= Math.min(baseline, incumbent ?? Infinity)) return result(active ? 'maintained' : 'rejected');

    const sourceSince = [train, calibration, test].reduce((minimum, group) =>
        group.examples.reduce((bound, row) => Math.min(bound, row.received), minimum), now);
    const model = { schema: 1, method: 'calibrated_logistic', ...key, weights, temperature: scale, brier: candidate, baseline,
        samples: test.size, contributors: test.people, validatedThrough: testedThrough, createdAt: now, sourceSince,
        means: [1, 2, 3, 4].map(feature => expectation(train, row => row.x[feature])) };
    previous = active;
    active = { ...model, version: digest(JSON.stringify(model)).slice(0, 20) };
    observation = null;
    return result('published');
}
