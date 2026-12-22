// swift-tools-version:6.0
import PackageDescription

let package = Package(
    name: "PomoCat",
    platforms: [.macOS(.v14)],
    targets: [
        .target(name: "PomoCatCore"),
        .executableTarget(name: "PomoCat", dependencies: ["PomoCatCore"]),
        .testTarget(name: "PomoCatCoreTests", dependencies: ["PomoCatCore"]),
    ],
    swiftLanguageModes: [.v5]
)
