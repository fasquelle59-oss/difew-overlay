const cardFormat = /^(?:BG|TB_Bacon)[A-Za-z0-9_]{2,54}$/;
const actionCodes = new Set(['buy', 'buySpell', 'sell', 'roll', 'freezeToggle', 'upgrade']);
const validCard = card => typeof card === 'string' && cardFormat.test(card);
const within = (value, min, max) => Number.isSafeInteger(value) && value >= min && value <= max;

function array(value, limit) {
    try {
        const items = JSON.parse(value);
        return Array.isArray(items) && items.length <= limit ? items : [];
    } catch { return []; }
}

function cards(values) {
    return Array.isArray(values) && values.length <= 10 && values.every(validCard) ? [...new Set(values)].sort() : [];
}

function summarize(items, top) {
    const samples = items.length;
    const place = items.reduce((sum, item) => sum + item.place, 0) / samples;
    const first = items.filter(item => item.place === 1).length / samples;
    const rate = items.filter(item => item.place <= top).length / samples;
    const z = 1.959964;
    const correction = z * z / samples;
    const center = (rate + correction / 2) / (1 + correction);
    const half = z * Math.sqrt((rate * (1 - rate) + correction / 4) / samples) / (1 + correction);
    return { samples, averagePlace: place, firstPlace: first, top: rate,
        low: Math.min(rate, Math.max(0, center - half)), high: Math.max(rate, Math.min(1, center + half)) };
}

function remember(groups, key, initial, action) {
    if (!groups.has(key)) groups.set(key, initial());
    action(groups.get(key));
}

function strongest(groups, minimum, limit) {
    return [...groups.values()].filter(item => item.count >= minimum)
        .sort((a, b) => b.count - a.count).slice(0, limit);
}

function* formations(board) {
    for (let first = 0; first < board.length - 1; first++)
        for (let second = first + 1; second < board.length; second++) {
            yield [board[first], board[second]];
            for (let third = second + 1; third < board.length; third++)
                yield [board[first], board[second], board[third]];
        }
}

function findCompositions(discovery, validation, threshold, top) {
    const groups = new Map();
    for (const match of discovery) {
        if (!match.formation) continue;
        const { tier, board } = match.formation;
        for (const pieces of formations(board)) {
            const key = tier + '/' + pieces.join('/');
            remember(groups, key, () => ({ tier, pieces, count: 0 }), item => item.count++);
        }
    }

    return strongest(groups, threshold, 80).flatMap(({ tier, pieces }) => {
        const withPieces = [], without = [];
        for (const match of validation) {
            if (match.formation?.tier !== tier) continue;
            (pieces.every(piece => match.formation.board.includes(piece)) ? withPieces : without).push(match);
        }
        if (withPieces.length < threshold || without.length < threshold) return [];
        const observed = summarize(withPieces, top), comparison = summarize(without, top);
        return [{ tier, pieces, observed, comparison,
            evidence: observed.low > comparison.high ? 'positive' : observed.high < comparison.low ? 'negative' : 'uncertain' }];
    }).sort((a, b) => b.observed.samples - a.observed.samples).slice(0, 20);
}

function context(decision) {
    const { tier, gold, life } = decision ?? {};
    if (!within(tier, 1, 7) || !within(gold, 0, 100) || !within(life, 1, 1000)) return null;
    return { tier, goldBand: gold <= 2 ? 0 : gold <= 5 ? 1 : gold <= 8 ? 2 : 3,
        lifeBand: life <= 12 ? 0 : life <= 25 ? 1 : 2 };
}

function analyzePurchases(discovery, validation, threshold, top) {
    const groups = new Map();
    for (const match of discovery) {
        const entry = match.purchase;
        if (!entry) continue;
        for (const offered of entry.offers) {
            if (offered === entry.target) continue;
            const options = [entry.target, offered].sort();
            const key = entry.key + '/' + options.join('/');
            remember(groups, key, () => ({ ...entry.context, key: entry.key, options, count: 0 }), item => item.count++);
        }
    }
    return strongest(groups, threshold * 2, 120).flatMap(({ tier, goldBand, lifeBand, key, options }) => {
        const left = [], right = [];
        for (const match of validation) {
            const entry = match.purchase;
            if (entry?.key !== key || !options.every(card => entry.offers.includes(card))) continue;
            if (entry.target === options[0]) left.push(match);
            if (entry.target === options[1]) right.push(match);
        }
        if (left.length < threshold || right.length < threshold) return [];
        return [{ tier, goldBand, lifeBand, options, left: summarize(left, top), right: summarize(right, top) }];
    }).sort((a, b) => b.left.samples + b.right.samples - a.left.samples - a.right.samples).slice(0, 20);
}

function analyzeActions(discovery, validation, threshold, top) {
    const contexts = new Map();
    for (const match of discovery) {
        if (!match.decision) continue;
        const { key, kind } = match.decision;
        remember(contexts, key, () => new Map(), kinds => kinds.set(kind, (kinds.get(kind) ?? 0) + 1));
    }
    const outputs = new Map();
    for (const match of validation) {
        if (!match.decision) continue;
        const { key, kind, context } = match.decision;
        const prior = contexts.get(key);
        if (!prior || (prior.get(kind) ?? 0) < threshold) continue;
        remember(outputs, key, () => ({ ...context, groups: new Map() }), item => {
            remember(item.groups, kind, () => [], matches => matches.push(match));
        });
    }
    return [...outputs.values()].map(({ groups, ...context }) => ({ ...context, outcomes: [...groups]
        .filter(([, values]) => values.length >= threshold)
        .map(([action, values]) => ({ action, observed: summarize(values, top) }))
        .sort((a, b) => b.observed.samples - a.observed.samples) }))
        .filter(item => item.outcomes.length >= 2).slice(0, 20);
}

export function analyze(rows, { patch, mode, round, threshold }) {
    const unique = new Map();
    for (const row of rows) {
        if (row.patch !== patch || row.mode !== mode || !within(row.place, 1, mode === 'duo' ? 4 : 8) ||
            typeof row.member !== 'string' || row.member.length === 0 || !Number.isSafeInteger(row.played) ||
            (unique.get(row.member)?.played ?? -Infinity) >= row.played) continue;
        const snapshot = array(row.snapshots, 40).find(s => s?.round === round && within(s.tier, 1, 7));
        const board = cards(snapshot?.board);
        const formation = board.length >= 2 ? { tier: snapshot.tier, board: board.slice(0, 7) } : null;
        const decisions = array(row.decisions, 120).filter(d => d?.round === round && actionCodes.has(d.action) && context(d));
        const first = decisions[0];
        const buy = decisions.find(d => d.action === 'buy' && validCard(d.target) && cards(d.offers).includes(d.target));
        if (!formation && !first) continue;
        const values = d => {
            const c = context(d);
            return { context: c, key: [c.tier, c.goldBand, c.lifeBand].join('/') };
        };
        unique.set(row.member, { played: row.played, place: row.place, formation,
            purchase: buy ? { ...values(buy), target: buy.target, offers: cards(buy.offers) } : null,
            decision: first ? { ...values(first), kind: first.action } : null });
    }
    const matches = [...unique.values()].sort((a, b) => a.played - b.played);
    const cutoff = matches[Math.floor(matches.length * .65)]?.played;
    const discovery = matches.filter(match => match.played < cutoff);
    const validation = matches.filter(match => match.played >= cutoff);
    const top = mode === 'duo' ? 2 : 4;
    const base = { patch, mode, round, top, minContributors: threshold };
    if (discovery.length < threshold * 2 || validation.length < threshold * 2)
        return { ...base, status: 'insufficient', compositions: [], purchases: [], actions: [] };
    const compositions = findCompositions(discovery, validation, threshold, top);
    const purchases = analyzePurchases(discovery, validation, threshold, top);
    const actions = analyzeActions(discovery, validation, threshold, top);
    return { ...base, status: compositions.length + purchases.length + actions.length > 0 ? 'observations' : 'insufficient',
        compositions, purchases, actions };
}
