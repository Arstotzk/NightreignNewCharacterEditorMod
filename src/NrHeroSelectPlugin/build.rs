use std::{env, fs, path::PathBuf, process::Command};

fn main() {
    if env::var("CARGO_CFG_TARGET_OS").as_deref() != Ok("windows") {
        return;
    }
    let version = env!("CARGO_PKG_VERSION");
    let numeric = format!("{},{},{},0",
        env!("CARGO_PKG_VERSION_MAJOR"), env!("CARGO_PKG_VERSION_MINOR"),
        env!("CARGO_PKG_VERSION_PATCH"));
    let name = env!("CARGO_PKG_NAME");
    let output = PathBuf::from(env::var_os("OUT_DIR").expect("OUT_DIR"));
    let rc = output.join("version.rc");
    let object = output.join("version.o");
    fs::write(&rc, format!(r#"
1 VERSIONINFO
FILEVERSION {numeric}
PRODUCTVERSION {numeric}
FILEOS 0x40004
FILETYPE 0x2
BEGIN
  BLOCK "StringFileInfo"
  BEGIN
    BLOCK "040904b0"
    BEGIN
      VALUE "FileVersion", "{version}"
      VALUE "ProductVersion", "{version}"
      VALUE "ProductName", "{name}"
    END
  END
  BLOCK "VarFileInfo"
  BEGIN
    VALUE "Translation", 0x0409, 1200
  END
END
"#)).expect("write DLL version resource");
    let status = Command::new("windres").args(["-O", "coff"])
        .arg(rc).arg(&object).status().expect("run MinGW windres");
    assert!(status.success(), "windres failed");
    println!("cargo:rustc-link-arg-cdylib={}", object.display());
}
