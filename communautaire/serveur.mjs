import { createHash, randomBytes } from 'node:crypto';
import { createServer } from 'node:http';
import { resolve } from 'node:path';
import { pathToFileURL } from 'node:url';
import { DatabaseSync } from 'node:sqlite';
import { analyze } from './analyse.mjs';
import { modelKey } from './evolution.mjs';
import { modelRegistry, runScheduledModels } from './registre-modeles.mjs';

const day = 86_400_000;
const maxBody = 32_768;
const patchFormat = /^[0-9]{2,3}\.[0-9]{1,3}(?:\.[0-9]{1,3})?(?:\.[0-9]{3,8})?$/;
const cardFormat = /^(?:BG|TB_Bacon)[A-Za-z0-9_]{2,54}$/;
const uuidFormat = /^[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}$/i;

const hash = (token) => createHash('sha256').update(token).digest('hex');
const isInteger = (x, min, max) => Number.isSafeInteger(x) && x >= min && x <= max;
const isCard = (card) => typeof card === 'string' && cardFormat.test(card);
const isBoard = (cards) => Array.isArray(cards) && cards.length <= 10 && cards.every(isCard);

function validate(game, now) {
    if (!game || Array.isArray(game) || typeof game !== 'object') return false;
    const allowed = ['id', 'patch', 'mode', 'playedAt', 'hero', 'place', 'mmr', 'snapshots', 'decisions'];
    if (Object.keys(game).some(key => !allowed.includes(key))) return false;
    const { id, patch, mode, playedAt, hero, place, mmr, snapshots, decisions } = game;
    if (typeof id !== 'string' || !uuidFormat.test(id) || typeof patch !== 'string' || !patchFormat.test(patch) ||
        !['solo', 'duo'].includes(mode) || typeof hero !== 'string' || !cardFormat.test(hero) ||
        !isInteger(playedAt, now - 60 * day, now + 3_600_000) || !isInteger(place, 1, mode === 'duo' ? 4 : 8) ||
        (mmr != null && !isInteger(mmr, 0, 40_000))) return false;
    if (snapshots != null && (!Array.isArray(snapshots) || snapshots.length > 40)) return false;
    let last = 0;
    for (const snapshot of snapshots ?? []) {
        if (!snapshot || Array.isArray(snapshot) || typeof snapshot !== 'object' ||
            Object.keys(snapshot).some(k => !['round', 'tier', 'gold', 'life', 'board', 'offers'].includes(k)) ||
            !isInteger(snapshot.round, last + 1, 60) || !isInteger(snapshot.tier, 1, 7) ||
            !isInteger(snapshot.gold, 0, 100) || !isInteger(snapshot.life, 0, 1000)) return false;
        if (!isBoard(snapshot.board) || !isBoard(snapshot.offers)) return false;
        last = snapshot.round;
    }
    if (decisions == null) return true;
    if (!Array.isArray(decisions) || decisions.length > 120) return false;
    let order = 0;
    last = 1;
    for (const decision of decisions) {
        if (!decision || Array.isArray(decision) || typeof decision !== 'object' ||
            Object.keys(decision).some(k => !['order', 'round', 'action', 'target', 'tier', 'gold', 'life', 'board', 'offers', 'hand'].includes(k)) ||
            !isInteger(decision.order, order + 1, 1000) || !isInteger(decision.round, last, 60) ||
            !['buy', 'buySpell', 'sell', 'roll', 'freezeToggle', 'upgrade'].includes(decision.action) ||
            (decision.target != null && !isCard(decision.target)) || (decision.tier != null && !isInteger(decision.tier, 1, 7)) ||
            (decision.gold != null && !isInteger(decision.gold, 0, 100)) || (decision.life != null && !isInteger(decision.life, 0, 1000)) ||
            !isBoard(decision.board) || !isBoard(decision.offers) || !isBoard(decision.hand)) return false;
        order = decision.order;
        last = decision.round;
    }
    return true;
}

function readBody(request) {
    return new Promise((ok, fail) => {
        let size = 0;
        const chunks = [];
        request.on('data', chunk => {
            size += chunk.length;
            if (size <= maxBody) chunks.push(chunk);
            else fail(413);
        });
        request.on('end', () => {
            try { ok(JSON.parse(Buffer.concat(chunks).toString('utf8'))); }
            catch { fail(400); }
        });
        request.on('error', () => fail(400));
    });
}

export function startCommunity({ database = ':memory:', retention = 60, now = Date.now, anonymity = 10, modelInterval = 0 } = {}) {
    if (!isInteger(retention, 1, 365) || !isInteger(anonymity, 1, 1000)) throw new TypeError('Configuration invalide');
    const db = new DatabaseSync(database);
    db.exec(
        'PRAGMA busy_timeout=1000; PRAGMA foreign_keys = ON; PRAGMA journal_mode = WAL; PRAGMA secure_delete = ON;' +
        'CREATE TABLE IF NOT EXISTS member (fingerprint TEXT PRIMARY KEY, created INTEGER NOT NULL) STRICT;' +
        'CREATE TABLE IF NOT EXISTS game (member TEXT NOT NULL REFERENCES member ON DELETE CASCADE, id TEXT NOT NULL, ' +
            'patch TEXT NOT NULL, mode TEXT NOT NULL, hero TEXT NOT NULL, place INTEGER NOT NULL, mmr INTEGER, ' +
            'played INTEGER NOT NULL, received INTEGER NOT NULL, snapshots TEXT, decisions TEXT, PRIMARY KEY(member,id)) STRICT;' +
        'CREATE INDEX IF NOT EXISTS aggregate_game ON game(patch,mode,hero,member);' +
        'CREATE INDEX IF NOT EXISTS game_retention ON game(received);'
    );
    db.exec('BEGIN IMMEDIATE');
    try {
        if (!db.prepare('PRAGMA table_info(game)').all().some(column => column.name === 'decisions'))
            db.exec('ALTER TABLE game ADD COLUMN decisions TEXT');
        db.exec('COMMIT');
    } catch (error) {
        db.exec('ROLLBACK');
        db.close();
        throw error;
    }
    const register = db.prepare('INSERT INTO member VALUES (?,?)');
    const member = db.prepare('SELECT 1 FROM member WHERE fingerprint=?');
    const deleteMember = db.prepare('DELETE FROM member WHERE fingerprint=?');
    const memberScopes = db.prepare('SELECT DISTINCT patch,mode FROM game WHERE member=?');
    const models = modelRegistry(db);
    const deleteGames = db.prepare('DELETE FROM game WHERE received < ?');
    const deleteInactive = db.prepare('DELETE FROM member WHERE created < ? AND NOT EXISTS (SELECT 1 FROM game WHERE member=fingerprint)');
    const recent = db.prepare('SELECT COUNT(*) AS n FROM game WHERE member=? AND received>=?');
    const insert = db.prepare('INSERT OR IGNORE INTO game(member,id,patch,mode,hero,place,mmr,played,received,snapshots,decisions) VALUES (?,?,?,?,?,?,?,?,?,?,?)');
    const existing = db.prepare('SELECT 1 FROM game WHERE member=? AND id=?');
    const aggregate = db.prepare(
        'SELECT hero, COUNT(*) AS samples, COUNT(DISTINCT member) AS contributors, AVG(place) AS averagePlace, ' +
        'AVG(place=1) AS firstPlace, AVG(place<=4) AS topFour, AVG(place<=2) AS topTwo, MIN(played) AS since, MAX(played) AS until ' +
        'FROM game WHERE patch=? AND mode=? AND played>=? AND played<=? ' +
        'GROUP BY hero HAVING COUNT(DISTINCT member)>=? ORDER BY samples DESC LIMIT 300'
    );
    const analysisRows = db.prepare(
        'SELECT member, patch, mode, played, place, snapshots, decisions FROM (' +
        'SELECT member, patch, mode, played, place, snapshots, decisions, ' +
        'ROW_NUMBER() OVER (PARTITION BY member ORDER BY played DESC, received DESC, id) AS contribution ' +
        'FROM game WHERE patch=? AND mode=? AND received>=? AND (snapshots IS NOT NULL OR decisions IS NOT NULL)) ' +
        'WHERE contribution<=5 ORDER BY played DESC LIMIT 5000'
    );
    const observedReports = new Map();
    let lastPurge = -Infinity;
    const rate = new Map();
    const limiter = (key, max, time) => {
        let entry = rate.get(key);
        if (!entry || entry.expires <= time) {
            if (rate.size > 2000) return false;
            entry = { expires: time + 60_000, count: 0 };
            rate.set(key, entry);
        }
        return ++entry.count <= max;
    };
    const cleanup = setInterval(() => {
        const time = now();
        for (const [key, value] of rate) if (value.expires <= time) rate.delete(key);
        try { purge(time); }
        catch { console.error('Nettoyage périodique SQLite différé.'); }
    }, 60_000);
    cleanup.unref();

    function purge(time) {
        if (time - lastPurge < 60_000) return;
        const cutoff = time - retention * day;
        db.exec('BEGIN IMMEDIATE');
        try {
            if (deleteGames.run(cutoff).changes > 0) {
                models.expire(cutoff);
                observedReports.clear();
            }
            deleteInactive.run(cutoff);
            db.exec('COMMIT');
        } catch (error) {
            db.exec('ROLLBACK');
            throw error;
        }
        lastPurge = time;
    }

    const server = createServer({ requestTimeout: 8000, headersTimeout: 5000, maxHeaderSize: 4096 }, async (request, response) => {
        const json = (code, payload) => {
            response.writeHead(code, { 'Content-Type': 'application/json; charset=utf-8', 'Cache-Control': 'no-store', 'X-Content-Type-Options': 'nosniff' });
            response.end(JSON.stringify(payload));
        };
        const time = now();
        try {
            purge(time);
            const url = new URL(request.url, 'http://localhost');
            if ((request.method === 'POST' || request.method === 'DELETE') &&
                (request.headers.origin !== undefined || request.headers['sec-fetch-site'] === 'cross-site'))
                return json(403, { error: 'browser_write_not_allowed' });
            const ip = request.socket.remoteAddress || '?';
            if (!limiter('ip:' + ip, 120, time)) return json(429, { error: 'rate_limit' });
            if (request.method === 'GET' && url.pathname === '/health')
                return json(200, { service: 'difew-community', version: 1, retentionDays: retention, minContributors: anonymity });
            if (request.method === 'GET' && url.pathname === '/v1/stats') {
                const patch = url.searchParams.get('patch');
                const mode = url.searchParams.get('mode');
                if (!patchFormat.test(patch ?? '') || !['solo', 'duo'].includes(mode)) return json(400, { error: 'invalid_filter' });
                const start = patch === '37.2.1' ? Date.UTC(2026, 11, 7) : 0;
                const selected = aggregate.all(patch, mode, start, time, anonymity);
                const rows = selected.map(({since, until, ...row}) => mode === 'duo' ? { ...row, topFour: null } : { ...row, topTwo: null });
                return json(200, { patch, mode, minContributors: anonymity, rows,
                    observedFrom: selected.length ? new Date(Math.min(...selected.map(row => row.since))).toISOString() : null,
                    observedTo: selected.length ? new Date(Math.max(...selected.map(row => row.until))).toISOString() : null });
            }
            if (request.method === 'GET' && url.pathname === '/v1/analysis') {
                if (!limiter('analysis:' + ip, 12, time)) return json(429, { error: 'rate_limit' });
                const patch = url.searchParams.get('patch');
                const mode = url.searchParams.get('mode');
                const round = Number(url.searchParams.get('round'));
                if (!patchFormat.test(patch ?? '') || !['solo', 'duo'].includes(mode) || !isInteger(round, 1, 60))
                    return json(400, { error: 'invalid_filter' });
                const key = [patch, mode, round].join('/');
                let report = observedReports.get(key);
                if (!report) {
                    report = analyze(analysisRows.all(patch, mode, time - retention * day),
                        { patch, mode, round, threshold: anonymity });
                    if (observedReports.size >= 16) observedReports.delete(observedReports.keys().next().value);
                    observedReports.set(key, report);
                }
                return json(200, report);
            }
            if (request.method === 'GET' && url.pathname === '/v1/model') {
                const key = modelKey(url.searchParams.get('patch'), url.searchParams.get('mode'),
                    Number(url.searchParams.get('round')), url.searchParams.get('target'));
                if (!key) return json(400, { error: 'invalid_filter' });
                const entry = models.get(key);
                if (!entry.active || entry.active.sourceSince < time - retention * day)
                    return json(200, { ...key, status: 'unavailable' });
                const { sourceSince, means, ...model } = entry.active;
                return json(200, { ...key, status: 'available', model });
            }
            if (request.method === 'POST' && url.pathname === '/v1/identity') {
                if (!limiter('identity:' + ip, 3, time)) return json(429, { error: 'rate_limit' });
                const token = randomBytes(32).toString('base64url');
                register.run(hash(token), time);
                return json(201, { token, retentionDays: retention });
            }
            const auth = /^Bearer ([A-Za-z0-9_-]{43})$/.exec(request.headers.authorization ?? '');
            const fingerprint = auth ? hash(auth[1]) : null;
            if (request.method === 'DELETE' && url.pathname === '/v1/identity') {
                if (!fingerprint || !member.get(fingerprint)) return json(401, { error: 'unauthorized' });
                db.exec('BEGIN IMMEDIATE');
                let removed;
                try {
                    const scopes = memberScopes.all(fingerprint);
                    removed = deleteMember.run(fingerprint);
                    if (scopes.length > 0) models.invalidate(scopes);
                    db.exec('COMMIT');
                } catch (error) {
                    db.exec('ROLLBACK');
                    throw error;
                }
                if (removed.changes > 0) observedReports.clear();
                return json(200, { removed: removed.changes === 1 });
            }
            if (request.method === 'POST' && url.pathname === '/v1/games') {
                if (!fingerprint || !member.get(fingerprint)) return json(401, { error: 'unauthorized' });
                if (!limiter('member:' + fingerprint, 30, time)) return json(429, { error: 'rate_limit' });
                if (!request.headers['content-type']?.toLowerCase().startsWith('application/json'))
                    return json(415, { error: 'unsupported_media' });
                if (Number(request.headers['content-length'] ?? 0) > maxBody) return json(413, { error: 'body_too_large' });
                const game = await readBody(request);
                if (!validate(game, time)) return json(422, { error: 'invalid_game' });
                if (!member.get(fingerprint)) return json(401, { error: 'unauthorized' });
                const gameId = game.id.toLowerCase();
                if (existing.get(fingerprint, gameId)) return json(200, { accepted: false, duplicate: true });
                if (recent.get(fingerprint, time - day).n >= 100) return json(429, { error: 'daily_quota' });
                insert.run(fingerprint, gameId, game.patch, game.mode, game.hero, game.place,
                    game.mmr ?? null, game.playedAt, time, game.snapshots ? JSON.stringify(game.snapshots) : null,
                    game.decisions ? JSON.stringify(game.decisions) : null);
                observedReports.clear();
                return json(201, { accepted: true });
            }
            return json(404, { error: 'not_found' });
        } catch (error) {
            const code = error === 413 || error === 400 ? error : 500;
            if (!response.headersSent) json(code, { error: code === 500 ? 'internal_error' : 'invalid_body' });
        }
    });
    server.on('close', () => { clearInterval(cleanup); db.close(); });
    if (modelInterval > 0 && database !== ':memory:') runScheduledModels(server, { database, retention, interval: modelInterval });
    return server;
}

if (process.argv[1] && import.meta.url === pathToFileURL(resolve(process.argv[1])).href) {
    const port = Number(process.env.DIFEW_PORT ?? 8765);
    const database = process.env.DIFEW_DB ?? 'difew-community.sqlite';
    const minutes = Number(process.env.DIFEW_MODEL_INTERVAL_MINUTES ?? 30);
    if (!isInteger(minutes, 0, 1440)) throw new TypeError('Intervalle de validation invalide.');
    const server = startCommunity({ database, modelInterval: minutes * 60_000 });
    server.listen(port, '127.0.0.1', () => console.log('Difew Community · http://127.0.0.1:' + port));
    process.once('SIGINT', () => server.close());
    process.once('SIGTERM', () => server.close());
}
