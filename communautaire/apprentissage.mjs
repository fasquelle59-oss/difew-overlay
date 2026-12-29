import { readFileSync, writeFileSync, renameSync } from 'node:fs';
import { basename, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';
import { DatabaseSync } from 'node:sqlite';

const sigmoid = score => 1 / (1 + Math.exp(-Math.max(-30, Math.min(30, score))));
const dot = (a, b) => a.reduce((sum, value, i) => sum + value * b[i], 0);
const brier = (examples, predict) => examples.reduce((sum, x) => sum + (predict(x) - x.y) ** 2, 0) / examples.length;
const contributors = examples => new Set(examples.map(x => x.member)).size;
const features = ['constante', 'niveau', 'plateau', 'vie', 'or'];

export function learn(rows, { patch, round = 5, minTrain = 250, minValidation = 80 } = {}) {
    const examples = [];
    for (const row of rows) {
        if (row.patch !== patch || row.mode !== 'solo' || typeof row.member !== 'string' ||
            !Number.isSafeInteger(row.played) || !Number.isInteger(row.place) || row.place < 1 || row.place > 8) continue;
        let snapshots;
        try { snapshots = JSON.parse(row.snapshots); } catch { continue; }
        if (!Array.isArray(snapshots)) continue;
        const s = snapshots.find(snapshot => snapshot?.round === round);
        if (!s || !Array.isArray(s.board) || ![s.tier, s.life, s.gold].every(Number.isFinite)) continue;
        examples.push({ member: row.member, played: row.played, y: Number(row.place <= 4),
            x: [1, (s.tier - 3) / 3, (Math.min(s.board.length, 7) - 3) / 4, (Math.min(s.life, 50) - 25) / 25, (Math.min(s.gold, 15) - 5) / 10] });
    }
    examples.sort((a, b) => a.played - b.played);
    const cutoff = examples[Math.floor(examples.length * 0.75)]?.played;
    const valid = examples.filter(x => x.played >= cutoff);
    const heldOut = new Set(valid.map(x => x.member));
    const train = examples.filter(x => x.played < cutoff && !heldOut.has(x.member));
    const audit = { patch, round, train: train.length, validation: valid.length,
        trainContributors: contributors(train), validationContributors: contributors(valid) };
    const bothClasses = xs => xs.some(x => x.y === 0) && xs.some(x => x.y === 1);
    if (train.length < minTrain || valid.length < minValidation || audit.trainContributors < 10 ||
        audit.validationContributors < 8 || !bothClasses(train) || !bothClasses(valid))
        return { status: 'donnees_insuffisantes', ...audit };

    // Chaque contributeur a le même poids global dans l’apprentissage.
    const counts = new Map();
    for (const x of train) counts.set(x.member, (counts.get(x.member) ?? 0) + 1);
    const weight = Array(features.length).fill(0);
    for (let epoch = 0; epoch < 300; epoch++) {
        const gradient = Array(features.length).fill(0);
        for (const x of train) {
            const error = (sigmoid(dot(weight, x.x)) - x.y) / counts.get(x.member);
            x.x.forEach((value, i) => gradient[i] += error * value);
        }
        weight.forEach((value, i) => weight[i] -= 0.25 * (gradient[i] / counts.size + (i === 0 ? 0 : 0.01 * value)));
    }

    const prior = train.reduce((sum, x) => sum + x.y / counts.get(x.member), 0) / counts.size;
    const naive = brier(valid, () => prior);
    const model = brier(valid, x => sigmoid(dot(weight, x.x)));
    if (model + 0.005 >= naive) return { status: 'aucun_gain_valide', ...audit, brierBaseline: naive, brierModel: model };
    return { status: 'candidat', schema: 1, method: 'logistic_top4_solo', ...audit, features, weights: weight,
        brierBaseline: naive, brierModel: model, trainedAt: new Date().toISOString() };
}

if (process.argv[1] && import.meta.url === pathToFileURL(resolve(process.argv[1])).href) {
    const [database, patch, output, roundText = '5'] = process.argv.slice(2);
    const round = Number(roundText);
    if (!database || !patch || !output || !Number.isInteger(round) || round < 1 || round > 20) {
        console.error('Usage : node apprentissage.mjs <base.sqlite> <patch> <rapport.json> [tour]');
        process.exitCode = 2;
    } else {
        const db = new DatabaseSync(database, { readOnly: true });
        try {
            const records = db.prepare('SELECT member, patch, mode, played, place, snapshots FROM game ' +
                'WHERE patch=? AND mode=? AND snapshots IS NOT NULL AND received>=? ORDER BY played DESC LIMIT 200000')
                .all(patch, 'solo', Date.now() - 60 * 86400000);
            const result = learn(records, { patch, round });
            try {
                const previous = JSON.parse(readFileSync(output, 'utf8'));
                if (previous.status === 'candidat')
                    writeFileSync(output + '.precedent', JSON.stringify(previous, null, 2));
            } catch (error) {
                if (error.code !== 'ENOENT') throw error;
            }
            writeFileSync(output + '.tmp', JSON.stringify(result, null, 2));
            renameSync(output + '.tmp', output);
            console.log(result.status + ' · ' + basename(output));
        } finally { db.close(); }
    }
}
