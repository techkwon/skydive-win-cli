// skydive-broker-launch: --setup이 등록한 예약 작업이 돌리는 작은 네이티브 프로그램.
//
// 예약 작업은 사용자 환경 변수(HKCU\Environment)를 물려받는데, 이 값들은 보통 권한 프로그램이 바꿀 수 있다.
// .NET은 그런 변수 몇 가지(COR_PROFILER 등)를 보고 DLL을 싣거나 파일을 쓰므로, 높은 권한으로 도는 .NET 도우미에
// 그대로 넘기면 안 된다. 그래서 이 프로그램이 물려받은 환경을 모두 버리고, 윈도우 API로 얻은 값만 넣은
// 새 환경으로 같은 폴더의 skydive-win-cli.exe --broker 를 띄운다. 인자는 받지 않는다.
//
// 빌드: rustc -C opt-level=s -C panic=abort -C strip=symbols -C target-feature=+crt-static launcher/main.rs -o src/launcher/skydive-broker-launch.exe
#![windows_subsystem = "windows"]

use std::ffi::OsString;
use std::os::windows::ffi::OsStringExt;
use std::os::windows::process::CommandExt;
use std::path::PathBuf;
use std::process::Command;

#[link(name = "kernel32")]
extern "system" {
    fn GetSystemWindowsDirectoryW(buffer: *mut u16, size: u32) -> u32;
}

const CREATE_NO_WINDOW: u32 = 0x0800_0000;

fn windows_dir() -> Option<PathBuf> {
    let mut buffer = [0u16; 512];
    let n = unsafe { GetSystemWindowsDirectoryW(buffer.as_mut_ptr(), buffer.len() as u32) } as usize;
    if n == 0 || n >= buffer.len() {
        return None;
    }
    Some(PathBuf::from(OsString::from_wide(&buffer[..n])))
}

fn main() {
    let code = run().unwrap_or(1);
    std::process::exit(code);
}

fn run() -> Option<i32> {
    let me = std::env::current_exe().ok()?;
    let helper = me.parent()?.join("skydive-win-cli.exe");
    let windows = windows_dir()?;
    let system32 = windows.join("System32");
    let drive: String = windows.to_str()?.chars().take(2).collect(); // "C:"
    let temp = windows.join("Temp");

    let mut path = OsString::from(&system32);
    path.push(";");
    path.push(&windows);

    Command::new(&helper)
        .arg("--broker")
        .env_clear()
        .env("SystemRoot", &windows)
        .env("windir", &windows)
        .env("SystemDrive", &drive)
        .env("ComSpec", system32.join("cmd.exe"))
        .env("PATH", path)
        .env("PATHEXT", ".COM;.EXE;.BAT;.CMD")
        .env("TEMP", &temp)
        .env("TMP", &temp)
        .current_dir(&system32)
        .creation_flags(CREATE_NO_WINDOW)
        .spawn()
        .ok()?;
    Some(0)
}
