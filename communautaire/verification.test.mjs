import test from 'node:test';
import assert from 'node:assert/strict';
import { createHash, randomUUID } from 'node:crypto';
import { once } from 'node:events';
import { spawn } from 'node:child_process';
import { DatabaseSync } from 'node:sqlite';
import { mkdtemp, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { setTimeout as pause } from 'node:timers/promises';
import { startCommunity } from './serveur.mjs';
import { learn } from './apprentissage.mjs';
import { analyze } from './analyse.mjs';
import { contributorPartition, evolve, modelKey } from './evolution.mjs';
import { cycle, modelRegistry } from './registre-modeles.mjs';

test('identités, consentement par requête authentifiée, validation, doublons, anonymat et suppression', async () => {
    let now = Date.now();
    const server = startCommunity({ now: () => now, anonymity: 2, retention: 1 });
    server.listen(0, '127.0.0.1');
    await once(server, 'listening');
    try {
        const base = 'http://127.0.0.1:' + server.address().port;
        const create = async () => (await (await fetch(base + '/v1/identity', { method: 'POST' })).json()).token;
        const browser = await fetch(base + '/v1/identity', { method: 'POST', headers: { origin: 'https://example.test' } });
        assert.equal(browser.status, 403);
        assert.equal((await browser.json()).error, 'browser_write_not_allowed');
        const token1 = await create();
        const token2 = await create();
        const game = { id: randomUUID(), patch: '36.1.0', mode: 'solo', playedAt: now, hero: 'BG20_HERO_100', place: 2,
            snapshots: [{ round: 5, gold: 3, life: 25, tier: 3, board: ['BG_A01'], offers: ['BG_A02'] }],
            decisions: [{ order: 1, round: 5, action: 'buy', gold: 3, target: 'BG_A02', board: ['BG_A01'], offers: ['BG_A02'], hand: [] }] };
        const send = (payload, token = token1) => fetch(base + '/v1/games', { method: 'POST',
            headers: { authorization: 'Bearer ' + token, 'content-type': 'application/json' }, body: JSON.stringify(payload) });
        const stats = () => fetch(base + '/v1/stats?patch=36.1.0&mode=solo').then(r => r.json());
        const analysis = () => fetch(base + '/v1/analysis?patch=36.1.0&mode=solo&round=5').then(r => r.json());
        assert.equal((await send(game, 'incorrect')).status, 401);
        assert.equal((await send({ ...game, nickname: 'Champ interdit' })).status, 422);
        assert.equal((await send({ ...game, decisions: [...game.decisions, game.decisions[0]] })).status, 422);
        assert.equal((await send(game)).status, 201);
        assert.equal((await send(game)).status, 200);
        assert.equal((await stats()).rows.length, 0);
        assert.equal((await send({ ...game, id: randomUUID(), place: 6 }, token2)).status, 201);
        const solo = await stats();
        assert.equal(solo.rows[0].averagePlace, 4);
        assert.equal(solo.observedFrom, new Date(now).toISOString());
        assert.equal(solo.observedTo, solo.observedFrom);
        assert.equal((await stats()).rows[0].topFour, 0.5);
        assert.deepEqual((await analysis()).compositions, []);
        assert.equal((await analysis()).status, 'insufficient');
        assert.equal((await fetch(base + '/v1/analysis?patch=36.1.0&mode=solo&round=61')).status, 400);
        const duo = { ...game, id: randomUUID(), mode: 'duo', place: 2 };
        assert.equal((await send(duo)).status, 201);
        assert.equal((await send({ ...duo, id: randomUUID(), place: 3 }, token2)).status, 201);
        const duos = await fetch(base + '/v1/stats?patch=36.1.0&mode=duo').then(r => r.json());
        assert.equal(duos.rows[0].topTwo, 0.5);
        assert.equal(duos.rows[0].topFour, null);
        assert.equal((await fetch(base + '/v1/identity', { method: 'DELETE', headers: { authorization: 'Bearer ' + token1 } })).status, 200);
        assert.equal((await stats()).rows.length, 0);
        assert.equal((await send(game)).status, 401);
        now += 86_400_000 + 60_001;
        assert.equal((await send(game, token2)).status, 401);
    } finally { await new Promise(resolve => server.close(resolve)); }
});

test('la cohorte du 37.2.1 expose la période des parties retenues', async () => {
    const start = Date.UTC(2026, 11, 7);
    const server = startCommunity({ now: () => start + 3600_000, anonymity: 2 });
    server.listen(0, '127.0.0.1');
    await once(server, 'listening');
    const base = 'http://127.0.0.1:' + server.address().port;
    try {
        for (const [playedAt, place] of [[start - 1000, 8], [start + 5000, 2], [start + 7000, 4]]) {
            const { token } = await fetch(base + '/v1/identity', { method: 'POST' }).then(r => r.json());
            const response = await fetch(base + '/v1/games', { method: 'POST', headers: {
                authorization: 'Bearer ' + token, 'content-type': 'application/json'
            }, body: JSON.stringify({ id: randomUUID(), patch: '37.2.1', mode: 'solo', playedAt,
                hero: 'BG20_HERO_100', place, snapshots: [] }) });
            assert.equal(response.status, 201);
        }
        const stats = await fetch(base + '/v1/stats?patch=37.2.1&mode=solo').then(r => r.json());
        assert.equal(stats.rows[0].samples, 2);
        assert.equal(stats.rows[0].averagePlace, 3);
        assert.equal(stats.observedFrom, new Date(start + 5000).toISOString());
        assert.equal(stats.observedTo, new Date(start + 7000).toISOString());
    } finally { await new Promise(resolve => server.close(resolve)); }
});

test('associations et décisions évaluées hors échantillon de découverte', () => {
    const config = { patch: '37.2.0', mode: 'solo', round: 8, threshold: 8 };
    const rows = Array.from({ length: 120 }, (_, i) => {
        const successful = i % 2 === 0;
        const snapshot = { round: 8, tier: 4, board: successful ? ['BG_META_A', 'BG_META_C'] : ['BG_META_B', 'BG_META_D'] };
        const decision = { round: 8, tier: 4, gold: 6, life: 19, action: successful ? 'buy' : 'roll' };
        const buy = { ...decision, action: 'buy', target: successful ? 'BG_META_A' : 'BG_META_B', offers: ['BG_META_A', 'BG_META_B'] };
        return { member: 'fixture-' + i, patch: config.patch, mode: config.mode, played: i, place: successful ? 2 : 7,
            snapshots: JSON.stringify([snapshot]), decisions: JSON.stringify([decision, buy]) };
    });
    const report = analyze(rows, config);
    assert.equal(report.status, 'observations');
    assert.ok(report.compositions.some(c => c.evidence === 'positive' && c.pieces.includes('BG_META_A')));
    assert.ok(report.compositions.some(c => c.evidence === 'negative' && c.pieces.includes('BG_META_B')));
    assert.deepEqual(report.purchases[0].options, ['BG_META_A', 'BG_META_B']);
    assert.equal(report.purchases[0].left.top, 1);
    assert.equal(report.purchases[0].right.top, 0);
    assert.deepEqual(new Set(report.actions[0].outcomes.map(a => a.action)), new Set(['buy', 'roll']));
    assert.ok(report.actions[0].outcomes.every(a => a.observed.samples >= config.threshold));
    assert.ok(!JSON.stringify(report).includes('fixture-'));
    const one = rows.map(row => ({ ...row, member: 'same-contributor' }));
    assert.equal(analyze(one, config).status, 'insufficient');
    assert.equal(analyze(rows, { ...config, patch: '38.0.0' }).status, 'insufficient');
});

test('apprentissage refuse une base vide ou les jeux de joueurs qui se recouvrent', () => {
    assert.equal(learn([], { patch: '36.1.0' }).status, 'donnees_insuffisantes');
    const singlePlayer = Array.from({ length: 600 }, (_, i) => ({ member: 'A', patch: '36.1.0', mode: 'solo', played: i, place: i % 2 + 4,
        snapshots: '[{"round":5,"gold":3,"life":8,"tier":3,"board":[]}]' }));
    assert.equal(learn(singlePlayer, { patch: '36.1.0' }).train, 0);
});

test('interopérabilité du client Windows avec l’API SQLite', {
    skip: !process.env.DIFEW_TEST_WINDOWS_EXE, timeout: 45_000
}, async () => {
    const server = startCommunity({ anonymity: 2 });
    server.listen(0, '127.0.0.1');
    await once(server, 'listening');
    const endpoint = 'http://127.0.0.1:' + server.address().port;
    try {
        const client = spawn(process.env.DIFEW_TEST_WINDOWS_EXE, ['--verify-community', endpoint],
            { windowsHide: true, stdio: 'ignore' });
        const timer = setTimeout(() => client.kill(), 30_000);
        try {
            const [code] = await once(client, 'exit');
            assert.equal(code, 0);
        } finally { clearTimeout(timer); }
    } finally { await new Promise(resolve => server.close(resolve)); }
});

test('le pipeline évalue un candidat sur un jeu temporel distinct', () => {
    const manufactured = Array.from({ length: 600 }, (_, i) => ({
        member: 'test-' + Math.floor(i / 10), patch: '36.1.0', mode: 'solo', played: i, place: i % 2 ? 3 : 7,
        snapshots: JSON.stringify([{ round: 5, gold: 3, life: i % 2 ? 35 : 8, tier: i % 2 ? 5 : 2, board: [] }])
    }));
    const result = learn(manufactured, { patch: '36.1.0' });
    assert.equal(result.status, 'candidat');
    assert.ok(result.brierModel < result.brierBaseline);
});

function evolutionRows(group, count, from, reverse = false, firstMember = null) {
    const members = [];
    if (firstMember) members.push(firstMember);
    for (let i = 0; members.length < 45; i++) {
        const member = group + '-' + i;
        if (contributorPartition(member) === group) members.push(member);
    }
    return Array.from({ length: count }, (_, i) => {
        const strong = i % 2 === 0;
        return { member: members[i % members.length], id: group + '-' + from + '-' + i,
            patch: '37.2.0', mode: 'solo', played: from + i, received: from + i,
            place: strong !== reverse ? i % 4 === 0 ? 1 : 2 : 8,
            snapshots: JSON.stringify([{ round: 5, tier: strong ? 5 : 2, life: strong ? 42 : 5, gold: 4, board: [] }]) };
    });
}

test('publication calibrée, refus de réutiliser une validation et repli sous dérive', () => {
    const now = 2_000_000_000_000;
    const data = [...evolutionRows('fit', 650, now - 60_000),
        ...evolutionRows('calibration', 260, now - 30_000), ...evolutionRows('test', 280, now - 15_000)];
    const key = modelKey('37.2.0', 'solo', 5, 'upper');
    const qualified = evolve(data, key, {}, { now });
    assert.equal(qualified.status, 'published');
    assert.ok(qualified.active.brier < qualified.active.baseline);
    assert.equal(evolve(data, key, qualified, { now }).active.version, qualified.active.version);
    assert.equal(evolve(data, modelKey('38.0.0', 'solo', 5, 'upper'), {}, { now }).status, 'insufficient');
    const repeating = data.map(row => ({ ...row, member: 'single-contributor' }));
    assert.equal(evolve(repeating, key, {}, { now }).status, 'insufficient');

    const drift = [...data, ...evolutionRows('monitor', 180, now - 1000, true)];
    const fallback = { ...qualified.active, version: 'fallback', weights: qualified.active.weights.map(x => -x) };
    assert.equal(evolve(drift, key, { ...qualified, previous: fallback }, { now }).active.version, 'fallback');
    assert.equal(evolve(drift, key, qualified, { now }).status, 'withdrawn');
    assert.equal(evolve(data, key, qualified, { now: now + 61 * 86400000 }).active, null);
});

test('publication de fond et retrait sur l’API du pilote', { timeout: 15_000 }, async () => {
    const folder = await mkdtemp(join(tmpdir(), 'difew-model-'));
    const database = join(folder, 'test.sqlite');
    let server;
    try {
        const now = Date.now();
        server = startCommunity({ database, modelInterval: 60_000 });
        let token, member;
        for (let i = 0; i < 10_000; i++) {
            token = String(i).padStart(43, 'A');
            member = createHash('sha256').update(token).digest('hex');
            if (contributorPartition(member) === 'fit') break;
        }
        const db = new DatabaseSync(database);
        try {
            const addMember = db.prepare('INSERT OR IGNORE INTO member VALUES (?, ?)');
            const addGame = db.prepare('INSERT INTO game(member,id,patch,mode,hero,place,played,received,snapshots) VALUES (?,?,?,?,?,?,?,?,?)');
            for (const row of [...evolutionRows('fit', 650, now - 60_000, false, member),
                ...evolutionRows('calibration', 260, now - 30_000), ...evolutionRows('test', 280, now - 15_000)]) {
                addMember.run(row.member, row.received);
                addGame.run(row.member, row.id, row.patch, row.mode, 'BG_MODEL_A', row.place, row.played, row.received, row.snapshots);
            }
        } finally { db.close(); }
        server.listen(0, '127.0.0.1');
        await once(server, 'listening');
        const base = 'http://127.0.0.1:' + server.address().port;
        const path = '/v1/model?patch=37.2.0&mode=solo&round=5&target=upper';
        let reply;
        for (let wait = 0; wait < 40; wait++) {
            reply = await (await fetch(base + path)).json();
            if (reply.status === 'available') break;
            await pause(125);
        }
        assert.equal(reply.status, 'available');
        assert.match(reply.model.version, /^[a-f0-9]{20}$/);
        assert.ok(reply.model.brier + .005 < reply.model.baseline);
        assert.equal(reply.model.sourceSince, undefined);
        assert.equal(reply.model.means, undefined);
        const revoked = await fetch(base + '/v1/identity', { method: 'DELETE', headers: { authorization: 'Bearer ' + token } });
        assert.equal(revoked.status, 200);
        assert.equal((await (await fetch(base + path)).json()).status, 'unavailable');
    } finally {
        if (server) await new Promise(resolve => server.close(resolve));
        await rm(folder, { recursive: true, force: true, maxRetries: 5, retryDelay: 100 });
    }
});

test('publication versionnée dans SQLite et invalidation après révocation', () => {
    const db = new DatabaseSync(':memory:');
    try {
        db.exec('CREATE TABLE game (member TEXT, id TEXT, patch TEXT, mode TEXT, played INTEGER, received INTEGER, place INTEGER, snapshots TEXT)');
        const insert = db.prepare('INSERT INTO game VALUES (?,?,?,?,?,?,?,?)');
        const now = 2_000_000_000_000;
        for (const row of [...evolutionRows('fit', 650, now - 60_000),
            ...evolutionRows('calibration', 260, now - 30_000), ...evolutionRows('test', 280, now - 15_000)])
            insert.run(row.member, row.id, row.patch, row.mode, row.played, row.received, row.place, row.snapshots);
        assert.deepEqual(cycle(db, { now, rounds: [5] }), { status: 'evaluated', checked: 2 });
        const registry = modelRegistry(db);
        const key = modelKey('37.2.0', 'solo', 5, 'upper');
        assert.equal(registry.get(key).active.patch, '37.2.0');
        const testedThrough = registry.get(key).testedThrough;
        const revision = registry.revision();
        registry.invalidate([{ patch: key.patch, mode: key.mode }]);
        assert.equal(registry.revision(), revision + 1);
        assert.equal(registry.get(key).active, undefined);
        assert.equal(registry.get(key).testedThrough, testedThrough);
        cycle(db, { now, rounds: [5] });
        assert.equal(registry.get(key).active, null);
    } finally { db.close(); }
});
