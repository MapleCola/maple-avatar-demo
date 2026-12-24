import SwiftUI

struct GameWalkControls:View {
    @ObservedObject var m:Studio
    let state:PlayerPresence
    var body:some View {
        VStack(alignment:.leading,spacing:6) {
            HStack {
                Text("플레이 중인 캐릭터").font(.headline)
                Spacer()
                Menu(state.active ? "지정 변경":"직접 지정") {
                    ForEach(state.names.indices,id:\.self) { i in
                        Button {m.setPlayed(i)} label:{
                            if i==state.manual {Label(state.names[i],systemImage:"checkmark")}
                            else {Text(state.names[i])}
                        }
                    }
                }.fixedSize().accessibilityIdentifier("game-manual")
                if state.active {
                    Button("지정 해제"){m.setPlayed(-1)}
                        .help("원래 선택한 캐릭터로 돌아갑니다.").accessibilityIdentifier("game-reset")
                }
            }
            Text("지정한 캐릭터가 산책 중이면 레벨이 가장 높은 다른 캐릭터가 대신해요.")
                .font(.caption).foregroundStyle(.secondary)
            if !state.status.isEmpty {Text(state.status).accessibilityIdentifier("game-status")}
            if !m.gameNote.isEmpty {Text(m.gameNote).font(.caption)}
        }
        .fixedSize(horizontal:false,vertical:true)
        .padding(10).background(teal.opacity(0.08),in:RoundedRectangle(cornerRadius:9))
    }
}
