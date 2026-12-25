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
                }.fixedSize().disabled(state.names.isEmpty)
                    .accessibilityIdentifier("game-manual")
                if state.active {
                    Button("지정 해제"){m.setPlayed(-1)}
                        .help("원래 선택한 캐릭터로 돌아갑니다.").accessibilityIdentifier("game-reset")
                }
            }
            Text("산책 중인 캐릭터를 지정하면 나머지 후보 중 레벨이 가장 높은 캐릭터가 대신해요. 후보가 없으면 그 자리만 쉬어요.")
                .font(.caption).foregroundStyle(.secondary).fixedSize(horizontal:false,vertical:true)
            if state.active {
                Text(state.names[state.manual]).font(.callout.weight(.medium))
                    .fixedSize(horizontal:false,vertical:true)
            }
            if !state.status.isEmpty {
                Text(state.status).fixedSize(horizontal:false,vertical:true)
                    .accessibilityIdentifier("game-status")
            }
            if !m.gameNote.isEmpty {Text(m.gameNote).font(.caption)}
        }
        .fixedSize(horizontal:false,vertical:true)
        .padding(10).background(teal.opacity(0.08),in:RoundedRectangle(cornerRadius:9))
    }
}
