"""Shared MUYEOK / CITIES_DO measurement lock. Python standard library only."""
import argparse
from contextlib import contextmanager
from datetime import datetime, timedelta
from hashlib import sha256
import json
import os
from pathlib import Path
import subprocess
import sys
import time
import uuid

SHARED = Path('D:/tools/bench_lock')

if os.name == 'nt':
    import ctypes as ct
    from ctypes import wintypes as wt
    SYNCHRONIZE = 0x00100000
    kernel = ct.WinDLL('kernel32', use_last_error=True)
    kernel.OpenProcess.argtypes = (wt.DWORD, wt.BOOL, wt.DWORD)
    kernel.OpenProcess.restype = wt.HANDLE
    kernel.WaitForSingleObject.argtypes = (wt.HANDLE, wt.DWORD)
    kernel.WaitForSingleObject.restype = wt.DWORD
    kernel.CloseHandle.argtypes = (wt.HANDLE,)
    kernel.CreateEventW.argtypes = (wt.LPVOID, wt.BOOL, wt.BOOL, wt.LPCWSTR)
    kernel.CreateEventW.restype = wt.HANDLE
    kernel.OpenEventW.argtypes = (wt.DWORD, wt.BOOL, wt.LPCWSTR)
    kernel.OpenEventW.restype = wt.HANDLE


def alive(pid):
    if os.name != 'nt':
        try:
            os.kill(pid, 0)
        except ProcessLookupError:
            return False
        except PermissionError:
            pass
        return True

    # On Windows os.kill(pid, 0) would terminate the process. Only request SYNCHRONIZE.
    handle = kernel.OpenProcess(SYNCHRONIZE, False, pid)
    if not handle:
        # ERROR_INVALID_PARAMETER means the PID does not exist. Access denied is not proof.
        return ct.get_last_error() != 87
    try:
        return kernel.WaitForSingleObject(handle, 0) != 0  # WAIT_OBJECT_0: exited
    finally:
        kernel.CloseHandle(handle)


def child_event(token):
    return f'Global\\bench_lock_{token}'


def child_alive(token):
    handle = kernel.OpenEventW(SYNCHRONIZE, False, child_event(token))
    if not handle:
        return ct.get_last_error() != 2  # Only ERROR_FILE_NOT_FOUND proves the last handle closed.
    kernel.CloseHandle(handle)
    return True


@contextmanager
def metadata(root):
    # Serialize read/check/unlink/create, including stale takeover and final release.
    # Closing the descriptor (even on process death) releases this short OS lock.
    root.mkdir(parents=True, exist_ok=True)
    with (root / '.guard').open('a+b') as gate:
        if os.name == 'nt':
            import msvcrt
            gate.seek(0)
            msvcrt.locking(gate.fileno(), msvcrt.LK_LOCK, 1)
        else:
            import fcntl
            fcntl.flock(gate.fileno(), fcntl.LOCK_EX)
        yield root / 'lock.json'


def read_lock(path):
    try:
        row = json.loads(path.read_text(encoding='utf-8'))
    except FileNotFoundError:
        return None
    if (not isinstance(row, dict) or type(row.get('pid')) is not int or not 0 < row['pid'] <= 0xffffffff
            or not all(isinstance(row.get(k), str) and row[k] for k in ('owner', 'purpose', 'started_at', 'expires_at'))):
        raise ValueError(f'잠금 형식 확인 필요: {path}')
    return row


def stale(row):
    if datetime.fromisoformat(row['expires_at']).astimezone() <= datetime.now().astimezone():
        return '만료'
    if alive(row['pid']):
        return ''
    if os.name == 'nt' and row.get('mode') == 'run' and row.get('token') and child_alive(row['token']):
        return ''
    return 'PID 종료'


def inspect_lock(path):
    # Only under .guard: an active publisher cannot still be writing the file.
    # Do not mistake I/O errors or an unfamiliar but complete record for a torn write.
    try:
        row = read_lock(path)
    except (json.JSONDecodeError, UnicodeDecodeError):
        return None, '기록 중단'
    return row, stale(row) if row else ''


def log(root, action, row):
    stamp = datetime.now().astimezone().isoformat(timespec='seconds')
    with (root / 'log.txt').open('a', encoding='utf-8') as out:
        print(stamp, action, json.dumps(row, ensure_ascii=False), file=out)


def manual_marker(root, owner):
    return root / ('.manual-' + sha256(owner.encode('utf-8')).hexdigest())


def acquire(root, args, token):
    announced = False
    while True:
        with metadata(root) as path:
            current, reason = inspect_lock(path)
            if not current or reason:
                if args.action == 'acquire' and not alive(args.pid):
                    raise ValueError('대기 중 수동 측정 PID가 종료됐습니다.')
                if reason:
                    log(root, '빼앗음:' + reason, current or {'file': path.name})
                    # A late release --owner can arrive even after intervening owners.
                    if current and current.get('mode') != 'run':
                        manual_marker(root, current['owner']).touch()
                    path.unlink()
                now = datetime.now().astimezone()
                row = dict(owner=args.owner, purpose=args.purpose, pid=args.pid, mode=args.action,
                           started_at=now.isoformat(), expires_at=(now + args.duration).isoformat(), token=token)
                if args.action == 'acquire' and manual_marker(root, args.owner).exists():
                    row['token_required'] = True
                fd = os.open(path, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600)
                try:
                    with os.fdopen(fd, 'w', encoding='utf-8') as out:
                        json.dump(row, out, ensure_ascii=False)
                    log(root, '잡음', row)
                except BaseException:
                    path.unlink(missing_ok=True)
                    raise
                return row
        if not announced:
            print('대기:', current['owner'], current['purpose'], current['started_at'], flush=True)
            announced = True
        time.sleep(10)


def release(root, owner, *, token=None, run_token=None):
    with metadata(root) as path:
        row = read_lock(path)
        if run_token is not None:
            # A timed-out run must leave its successor alone, even for the same owner.
            if (not row or row['owner'] != owner or row.get('mode') != 'run'
                    or row.get('token') != run_token):
                return
            # Ctrl+C can interrupt Popen after CreateProcess but before we get the child.
            if os.name == 'nt' and child_alive(run_token):
                return
        elif not row or row['owner'] != owner or row.get('mode') == 'run':
            raise ValueError('본인이 직접 acquire한 잠금만 release할 수 있습니다.')
        elif ((row.get('token_required') and token is None)
              or (token is not None and token != row.get('token'))):
            raise ValueError('현재 acquire에서 출력한 --token 값이 필요합니다.')
        path.unlink()
        log(root, '풂', row)


def describe(row):
    return f"{row['owner']} {row['purpose']} {row['started_at']} PID={row['pid']} 만료={row['expires_at']}"


def label(text):
    if not text.strip() or not text.isprintable():
        raise argparse.ArgumentTypeError('한 줄로 입력하세요.')
    return text.strip()


def arguments():
    parser = argparse.ArgumentParser(description='시간·FPS·draw call·메모리 측정만 직렬 실행')
    subs = parser.add_subparsers(dest='action', required=True)
    subs.add_parser('status')
    unlock = subs.add_parser('release')
    unlock.add_argument('--owner', required=True, type=label)
    unlock.add_argument('--token', type=label, help='acquire에서 출력한 토큰 (수동 잠금을 빼앗긴 소유자는 이후 필수)')
    for name in ('run', 'acquire'):
        sub = subs.add_parser(name)
        sub.add_argument('--owner', required=True, type=label)
        sub.add_argument('--purpose', required=name == 'run', default='수동 측정', type=label)
        sub.add_argument('--max-minutes', type=float, default=60, dest='minutes')
        if name == 'run':
            sub.set_defaults(pid=os.getpid())
            sub.add_argument('command', nargs=argparse.REMAINDER)
        else:
            sub.add_argument('--pid', type=int, default=os.getppid(), help='수동 측정의 생존 PID (기본: 부모 프로세스)')
    args = parser.parse_args()
    if args.action in ('run', 'acquire'):
        if not 0 < args.minutes < float('inf'):
            parser.error('--max-minutes는 양의 유한한 수여야 합니다.')
        try:
            args.duration = timedelta(minutes=args.minutes)
            datetime.now() + args.duration
        except OverflowError:
            parser.error('--max-minutes 값이 너무 큽니다.')
        if not args.duration or not 0 < args.pid <= 0xffffffff or not alive(args.pid):
            parser.error('유효한 시간과 실행 중인 PID가 필요합니다.')
        if args.action == 'run' and (len(args.command) < 2 or args.command[0] != '--'):
            parser.error('run에는 -- 뒤에 실행할 명령이 필요합니다.')
    return args


def start_command(command, token):
    if os.name != 'nt':
        return subprocess.Popen(command)

    # Inherit a per-run marker at CreateProcess time. Publishing the PID after Popen
    # would leave a window for wrapper death before the child was recorded.
    handle = kernel.CreateEventW(None, False, False, child_event(token))
    if not handle:
        raise ct.WinError(ct.get_last_error())
    try:
        os.set_handle_inheritable(handle, True)
        startup = subprocess.STARTUPINFO(lpAttributeList={'handle_list': [handle]})
        return subprocess.Popen(command, startupinfo=startup, stdin=sys.stdin, stdout=sys.stdout, stderr=sys.stderr)
    finally:
        kernel.CloseHandle(handle)  # The child's copy survives even if this wrapper is killed.


def run_command(command, token):
    try:
        child = start_command(command, token)
    except FileNotFoundError as exc:
        print(exc, file=sys.stderr)
        return 127
    with child:
        try:
            # An infinite Windows wait can defer Ctrl+C until a GUI program exits by itself.
            while True:
                try:
                    return child.wait(timeout=0.25 if os.name == 'nt' else None)
                except subprocess.TimeoutExpired:
                    continue
        except KeyboardInterrupt:
            if child.poll() is None:
                child.terminate()
                child.wait()
            raise


def main(root=SHARED):
    args = arguments()
    try:
        if os.name == 'nt' and args.action in ('run', 'acquire'):
            # A launcher can pass down the console's ignore-Ctrl+C flag, even in a new console.
            if kernel.GetConsoleCP() and not kernel.SetConsoleCtrlHandler(None, False):
                raise ct.WinError(ct.get_last_error())
        if args.action == 'status':
            with metadata(root) as path:
                row, reason = inspect_lock(path)
                if not row:
                    print(f'사용 가능({reason})' if reason else '사용 가능')
                else:
                    print(f'사용 가능({reason}):' if reason else '사용 중:', describe(row))
        elif args.action == 'release':
            release(root, args.owner, token=args.token)
            print('풂:', args.owner)
        elif args.action == 'acquire':
            row = acquire(root, args, uuid.uuid4().hex)
            print('잡음:', describe(row), 'token=' + row['token'])
        else:
            token = uuid.uuid4().hex
            try:
                acquire(root, args, token)
                return run_command(args.command[1:], token)
            finally:
                release(root, args.owner, run_token=token)
        return 0
    except KeyboardInterrupt:
        return 130
    except (ValueError, OSError) as exc:
        print('측정 잠금 오류:', exc, file=sys.stderr)
        return 1


if __name__ == '__main__':
    sys.exit(main())
