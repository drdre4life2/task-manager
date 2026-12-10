import { Suspense } from "react";
import { EditTaskScreen, TaskLoading } from "@/components/tasks/task-screens";

export default function Page() {
  return <Suspense fallback={<TaskLoading />}><EditTaskScreen /></Suspense>;
}
