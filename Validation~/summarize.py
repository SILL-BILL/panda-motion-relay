"""Local summary only. Run: python summarize.py <isolated Unity project>."""
from pathlib import Path
import csv
import json
import statistics
import sys

root = Path(sys.argv[1]) / 'Evidence' / 'HomeSecondary'
summary = {'acquisition': [], 'replay': []}
for file in sorted((root / 'Acquisition').glob('*/timing.csv')):
    with file.open() as stream:
        rows = list(csv.DictReader(stream))
    if len(rows) < 2:
        continue
    first, last = rows[0], rows[-1]
    gaps = [float(b['clipTime']) - float(a['clipTime']) for a, b in zip(rows, rows[1:])]
    result = {
        'condition': file.parent.name,
        'samples': len(rows),
        'actualFPS': (len(rows) - 1) / (float(last['wall']) - float(first['wall'])),
        'maxIntervalMs': max(gaps) * 1000,
        'missingFrameNumbers': sum(int(b['frame']) - int(a['frame']) - 1 for a, b in zip(rows, rows[1:])),
        'clipElapsed': float(last['clipTime']) - float(first['clipTime']),
        'physicalClockElapsed': float(last['simTime']) - float(first['simTime']),
        'medianReadMs': statistics.median(float(r['readMs']) for r in rows),
        'steps': sum(int(r['updates']) for r in rows),
        'skips': sum(int(r['skips']) for r in rows),
    }
    metadata = file.with_name('results.json')
    if metadata.exists():
        data = json.loads(metadata.read_text())
        for key in ['simulationFrequency', 'maxSteps', 'canceled', 'remainingTeams', 'remainingMagica']:
            result[key] = data[key]
    summary['acquisition'].append(result)
for file in sorted((root / 'Realtime').glob('*/results.json')):
    data = json.loads(file.read_text())
    with file.with_name('frames.csv').open() as stream:
        rows = [r for r in csv.DictReader(stream) if r['phase'] == 'PostRender']
    if len(rows) > 1:
        data['actualFPS'] = (len(rows) - 1) / (float(rows[-1]['wall']) - float(rows[0]['wall']))
        data['maxDt'] = max(float(r['dt']) for r in rows)
    summary['replay'].append(data)
# No hierarchy, source poses, credentials or file-system paths are included in this summary.
(root / 'summary.json').write_text(json.dumps(summary, indent=2) + '\n')
print(json.dumps(summary, indent=2))
