"""Real subprocess tests in private temporary directories; never touch a team's lock."""
import json
import os
from pathlib import Path
import subprocess as sp
import sys
import tempfile
import time
import unittest
from datetime import datetime, timedelta

PY = [sys.executable, '-B', '-X', 'utf8']
HERE = Path(__file__).resolve().parent
ENTRY = 'import sys, bench_lock; from pathlib import Path; sys.exit(bench_lock.main(Path(sys.argv.pop(1))))'
HOLD = 'import sys; print("entered", flush=True); sys.stdin.readline(); print("leaving")'


class LockTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory(prefix='bench-lock-test-')
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.lock = self.root / 'lock.json'
        self.cli = PY + ['-c', ENTRY, str(self.root)]

    def invoke(self, *args, code=0, **options):
        p = sp.run(self.cli + list(args), cwd=HERE, timeout=25, capture_output=True,
                   encoding='utf8', **options)
        self.assertEqual(p.returncode, code, (p.stdout, p.stderr))
        return p.stdout.strip()

    def record(self):
        return json.loads(self.lock.read_text(encoding='utf8'))

    def log(self):
        return (self.root / 'log.txt').read_text(encoding='utf8').splitlines()

    def hold(self, *options):
        cmd = self.cli + ['run', '--owner', 'A', '--purpose', '첫 측정', *options, '--', *PY, '-c', HOLD]
        p = sp.Popen(cmd, cwd=HERE, encoding='utf8', stdin=sp.PIPE, stdout=sp.PIPE, stderr=sp.STDOUT)
        self.addCleanup(self.close_worker, p)
        assert p.stdout is not None
        self.assertEqual(p.stdout.readline().strip(), 'entered')
        return p

    @staticmethod
    def close_worker(p):
        if p.poll() is None:
            p.communicate('\n', timeout=20)

    def test_concurrent_runs(self):
        first = self.hold()
        rec = self.record()
        self.assertEqual(rec['pid'], first.pid)
        # Keep A inside its command until B reports the occupied lock. No sleep-based start race.
        cmd = self.cli + ['run', '--owner', 'B', '--purpose', '둘', '--', *PY, '-c', 'print("B entered")']
        with sp.Popen(cmd, cwd=HERE, stdout=sp.PIPE, stderr=sp.STDOUT, encoding='utf8') as second:
            assert second.stdout is not None
            wait = second.stdout.readline().strip()
            self.assertEqual(wait, '대기: A 첫 측정 ' + rec['started_at'])
            self.assertIsNone(second.poll())
            self.assertEqual(self.record(), rec)
            self.assertEqual(first.communicate('\n', timeout=5)[0].strip(), 'leaving')
            self.assertEqual(first.returncode, 0)
            rest = second.communicate(timeout=25)[0].strip()
            self.assertEqual(rest, 'B entered')
            self.assertEqual(second.returncode, 0)
        self.assertFalse(self.lock.exists())
        lines = self.log()
        self.assertEqual(len(lines), 4)
        for line, action in zip(lines, ['잡음', '풂', '잡음', '풂']):
            self.assertIn(action, line)
        print(wait, '→ A 종료 →', rest, flush=True)

    def test_manual_owner_status(self):
        self.assertIn('사용 가능', self.invoke('status'))
        self.invoke('acquire', '--owner', '가', '--purpose', '도시 FPS')
        rec = self.record()
        self.assertEqual(rec['pid'], os.getpid())
        span = datetime.fromisoformat(rec['expires_at']) - datetime.fromisoformat(rec['started_at'])
        self.assertEqual(span, timedelta(minutes=60))
        info = self.invoke('status')
        for field in ('가', '도시 FPS', rec['started_at'], rec['expires_at'], str(os.getpid())):
            self.assertIn(field, info)
        self.invoke('release', '--owner', '나', code=1)
        self.assertEqual(self.record(), rec)
        self.invoke('release', '--owner', '가')
        self.assertFalse(self.lock.exists())

    def test_failure_and_bad_command(self):
        args = ['run', '--owner', 'A', '--purpose', '실패', '--']
        self.invoke(*args, *PY, '-c', 'raise SystemExit(23)', code=23)
        self.assertFalse(self.lock.exists())
        self.invoke(*args, str(self.root / 'not-an-executable.exe'), code=127)
        self.assertFalse(self.lock.exists())
        self.assertEqual(len(self.log()), 4)
        print('exit=23 / missing=127; both released', flush=True)

    def test_dead_pid(self):
        # A short-lived parent obtains a manual lock and exits without releasing it.
        helper = 'import sys,subprocess; sys.exit(subprocess.call(sys.argv[1:]))'
        with sp.Popen(PY + ['-c', helper, *self.cli, 'acquire', '--owner', 'gone'],
                      cwd=HERE, stdout=sp.PIPE) as proc:
            proc.communicate(timeout=10)
            self.assertEqual(proc.returncode, 0)
        self.assertEqual(self.record()['pid'], proc.pid)
        self.invoke('acquire', '--owner', 'next')
        self.assertEqual(self.record()['owner'], 'next')
        self.assertTrue(any('빼앗음' in s and 'gone' in s and 'PID' in s for s in self.log()))
        self.invoke('release', '--owner', 'next')
        self.assertFalse(self.lock.exists())
        print('dead PID', proc.pid, '→ next → released', flush=True)

    def test_expired_same_owner_is_not_released_by_old_run(self):
        first = self.hold('--max-minutes', '0.001')
        time.sleep(0.2)
        self.invoke('acquire', '--owner', 'A', '--purpose', '새 측정')
        new = self.record()
        self.assertEqual(new['purpose'], '새 측정')
        first.communicate('\n', timeout=5)
        self.assertEqual(first.returncode, 0)
        self.assertEqual(self.record(), new)
        self.assertTrue(any('빼앗음' in s and '만료' in s for s in self.log()))
        self.invoke('release', '--owner', 'A')
        self.assertFalse(self.lock.exists())

    def test_ctrl_c(self):
        self.interrupt_run(False)

    @unittest.skipUnless(os.name == 'nt', 'Windows console')
    def test_ctrl_c_when_command_ignores_it(self):
        self.interrupt_run(True)

    def interrupt_run(self, ignore):
        if os.name == 'nt':
            # Use an isolated hidden console. Never send a control event to the test host.
            startup = sp.STARTUPINFO()
            startup.dwFlags |= sp.STARTF_USESHOWWINDOW
            options = dict(creationflags=sp.CREATE_NEW_CONSOLE, startupinfo=startup)
            interrupt = '''import ctypes, os, time, sys, pathlib
k = ctypes.WinDLL('kernel32', use_last_error=True)
ids = (ctypes.c_uint32 * 8)()
if k.GetConsoleProcessList(ids, 8) != 2 or set(ids[:2]) != {os.getpid(), os.getppid()}:
    raise SystemExit('not an isolated console')
if sys.argv[1] == 'True' and not k.SetConsoleCtrlHandler(None, True): raise ctypes.WinError(ctypes.get_last_error())
if not k.GenerateConsoleCtrlEvent(0, 0): raise ctypes.WinError(ctypes.get_last_error())
time.sleep(3)
pathlib.Path(sys.argv[2]).touch()
'''
        else:
            options = dict(start_new_session=True)
            interrupt = 'import os, signal, time; os.kill(os.getppid(), signal.SIGINT); time.sleep(5)'
        marker = self.root / 'continued'
        self.invoke('run', '--owner', 'interrupt', '--purpose', 'Ctrl+C', '--', *PY, '-c',
                    interrupt, str(ignore), str(marker), code=130, **options)
        self.assertFalse(marker.exists(), 'Command ran to completion after Ctrl+C')
        self.assertFalse(self.lock.exists())
        self.assertEqual(len(self.log()), 2)
        self.assertIn('풂', self.log()[-1])
        print('Ctrl+C exit=130, released:', os.name, 'child ignores:', ignore, flush=True)

    def test_manual_release_cannot_unlock_run(self):
        first = self.hold()
        rec = self.record()
        self.invoke('release', '--owner', 'A', code=1)
        self.assertEqual(self.record(), rec)
        first.communicate('\n', timeout=5)
        self.assertEqual(first.returncode, 0)
        self.assertFalse(self.lock.exists())

    def test_old_manual_release_cannot_unlock_a_replacement(self):
        self.invoke('acquire', '--owner', 'same', '--max-minutes', '0.001')
        old = self.record()
        time.sleep(0.2)
        receipt = self.invoke('acquire', '--owner', 'same', '--purpose', 'replacement')
        new = self.record()
        self.assertNotEqual(old['token'], new['token'])
        self.invoke('release', '--owner', 'same', code=1)
        self.invoke('release', '--owner', 'same', '--token', old['token'], code=1)
        self.assertEqual(self.record(), new)
        self.assertIn(new['token'], receipt)
        self.invoke('release', '--owner', 'same', '--token', new['token'])
        self.assertFalse(self.lock.exists())

    def test_interrupted_lock_publication(self):
        for partial in (b'', b'{"owner":"partial",'):
            self.lock.write_bytes(partial)
            self.invoke('acquire', '--owner', 'recovered')
            self.assertEqual(self.record()['owner'], 'recovered')
            self.invoke('release', '--owner', 'recovered')
            self.assertFalse(self.lock.exists())

    def test_manual_handoff_through_another_owner(self):
        self.invoke('acquire', '--owner', 'A', '--max-minutes', '0.001')
        old = self.record()
        time.sleep(0.2)
        self.invoke('acquire', '--owner', 'B')
        self.invoke('release', '--owner', 'B')
        self.invoke('acquire', '--owner', 'A')
        new = self.record()
        self.invoke('release', '--owner', 'A', code=1)
        self.invoke('release', '--owner', 'A', '--token', old['token'], code=1)
        self.assertEqual(self.record(), new)
        self.invoke('release', '--owner', 'A', '--token', new['token'])
        self.assertFalse(self.lock.exists())

    @unittest.skipUnless(os.name == 'nt', 'Windows handle inheritance')
    def test_interrupt_immediately_after_create_process(self):
        # Interrupt after Windows creates the child, before the wait loop receives its Popen.
        import bench_lock
        from unittest.mock import patch
        children = []
        spawn = bench_lock.start_command

        def interrupt(command, token):
            children.append(spawn(command, token))
            raise KeyboardInterrupt

        child = 'import time; time.sleep(30)'
        cmd = ['bench_lock.py', 'run', '--owner', 'A', '--purpose', 'startup', '--', *PY, '-c', child]
        try:
            with patch.object(sys, 'argv', cmd), patch.object(bench_lock, 'start_command', interrupt):
                self.assertEqual(bench_lock.main(self.root), 130)
            self.assertEqual(len(children), 1)
            if children[0].poll() is None:
                self.assertTrue(self.lock.exists(), 'Live child lost its lock on startup interruption')
                self.assertIn('사용 중:', self.invoke('status'))
        finally:
            for proc in children:
                if proc.poll() is None:
                    proc.terminate()
                proc.wait(timeout=5)

    @unittest.skipUnless(os.name == 'nt', 'Windows wrapper termination')
    def test_wrapper_crash_cannot_overlap_an_orphan(self):
        # Only the wrapper we started is killed. Keep the foreground child blocked on our pipe.
        import bench_lock
        hold = 'import os, sys; print(os.getpid(), flush=True); sys.stdin.readline()'
        cmd = self.cli + ['run', '--owner', 'crash', '--purpose', 'child', '--', *PY, '-c', hold]
        with sp.Popen(cmd, cwd=HERE, stdin=sp.PIPE, stdout=sp.PIPE, encoding='utf8') as wrapper:
            assert wrapper.stdout is not None and wrapper.stdin is not None
            child_pid = int(wrapper.stdout.readline())
            try:
                self.assertTrue(bench_lock.alive(child_pid))
                wrapper.kill()
                wrapper.wait(timeout=5)
                time.sleep(0.2)
                info = self.invoke('status')
                if bench_lock.alive(child_pid):
                    self.assertIn('사용 중:', info, 'An active command must still be protected')
            finally:
                wrapper.stdin.close()
                wrapper.stdout.read()
        self.invoke('acquire', '--owner', 'next')
        self.invoke('release', '--owner', 'next')
        self.assertFalse(self.lock.exists())

    def test_bad_arguments(self):
        for value in ['0', 'nan', '-5', 'inf']:
            self.invoke('acquire', '--owner', 'A', '--max-minutes', value, code=2)
        self.invoke('run', '--owner', 'A', '--purpose', 'x', '--', code=2)
        self.assertFalse(self.lock.exists())


if __name__ == '__main__':
    unittest.main(verbosity=2)
